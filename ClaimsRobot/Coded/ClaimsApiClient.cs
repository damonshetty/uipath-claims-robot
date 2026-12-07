#nullable enable
using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace ClaimsRobot
{
    public sealed class ApiSubmitRequest
    {
        public string ApiBaseUrl { get; set; } = "";
        public string IdempotencyKey { get; set; } = "";
        public string BodyJson { get; set; } = "";
        public int PollAttempts { get; set; } = 2;
        public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(2);
    }

    public static class ApiSubmitKind
    {
        public const string Accepted = "Accepted";
        public const string BusinessRejection = "BusinessRejection";
        public const string SystemFailure = "SystemFailure";
    }

    public sealed class ApiSubmitResult
    {
        public string Kind { get; set; } = ApiSubmitKind.SystemFailure;
        public int StatusCode { get; set; }
        public string ClaimId { get; set; } = "";
        public string Status { get; set; } = "";
        public string Message { get; set; } = "";
    }

    /// <summary>
    /// Calls POST /claims and then GET /claims/{id}. HTTP status codes are classified here
    /// so the workflow can throw a business exception or a system exception in XAML,
    /// which is the split the Robotic Enterprise Framework expects.
    /// </summary>
    public sealed class ClaimsApiClient
    {
        private readonly HttpMessageHandler _handler;
        private readonly Action<TimeSpan> _sleep;

        public ClaimsApiClient(HttpMessageHandler handler, Action<TimeSpan>? sleep = null)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            _sleep = sleep ?? (delay =>
            {
                if (delay > TimeSpan.Zero) System.Threading.Thread.Sleep(delay);
            });
        }

        public static string ClassifyStatus(int statusCode)
        {
            if (statusCode == 202 || statusCode == 200) return ApiSubmitKind.Accepted;
            if (statusCode == 400 || statusCode == 409 || statusCode == 422) return ApiSubmitKind.BusinessRejection;
            if (statusCode >= 400 && statusCode < 500 && statusCode != 408 && statusCode != 429) return ApiSubmitKind.BusinessRejection;
            return ApiSubmitKind.SystemFailure;
        }

        public ApiSubmitResult Submit(ApiSubmitRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            var baseUrl = (request.ApiBaseUrl ?? "").Trim().TrimEnd('/');
            if (baseUrl.Length == 0)
            {
                return Failure(0, ApiSubmitKind.SystemFailure, "ApiBaseUrl is empty.");
            }

            if (string.IsNullOrWhiteSpace(request.IdempotencyKey))
            {
                return Failure(0, ApiSubmitKind.BusinessRejection, "Idempotency-Key is empty, so the request was not sent.");
            }

            try
            {
                using var client = new HttpClient(_handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(30) };
                using var post = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/claims");
                post.Headers.TryAddWithoutValidation("Idempotency-Key", request.IdempotencyKey.Trim());
                post.Headers.TryAddWithoutValidation("Accept", "application/json");
                post.Headers.TryAddWithoutValidation("User-Agent", "claims-robot-learning/1.0");
                post.Content = new StringContent(request.BodyJson ?? "", Encoding.UTF8, "application/json");

                using var postResponse = client.Send(post);
                var postBody = ReadBody(postResponse);
                var postCode = (int)postResponse.StatusCode;
                var postKind = ClassifyStatus(postCode);
                var claimId = ReadString(postBody, "claimId");
                var status = ReadString(postBody, "status");

                if (postKind == ApiSubmitKind.BusinessRejection)
                {
                    return new ApiSubmitResult
                    {
                        Kind = ApiSubmitKind.BusinessRejection,
                        StatusCode = postCode,
                        ClaimId = claimId,
                        Status = status,
                        Message = DescribeRejection(postCode, postBody)
                    };
                }

                if (postKind != ApiSubmitKind.Accepted || claimId.Length == 0)
                {
                    return Failure(postCode, ApiSubmitKind.SystemFailure, "POST /claims returned " + postCode + ". " + TrimForMessage(postBody));
                }

                var replay = ReadBool(postBody, "idempotentReplay");
                var latestStatus = status.Length == 0 ? "accepted" : status;
                var pollNote = "";
                var attempts = request.PollAttempts < 1 ? 1 : request.PollAttempts;
                for (var attempt = 1; attempt <= attempts; attempt++)
                {
                    if (request.PollInterval > TimeSpan.Zero) _sleep(request.PollInterval);
                    using var get = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/claims/" + claimId);
                    get.Headers.TryAddWithoutValidation("Accept", "application/json");
                    get.Headers.TryAddWithoutValidation("User-Agent", "claims-robot-learning/1.0");
                    using var getResponse = client.Send(get);
                    var getBody = ReadBody(getResponse);
                    var getCode = (int)getResponse.StatusCode;
                    if (getCode == 200)
                    {
                        var polled = ReadString(getBody, "status");
                        if (polled.Length > 0) latestStatus = polled;
                        pollNote = "";
                        break;
                    }

                    pollNote = " Status read returned " + getCode + ".";
                }

                var message = replay
                    ? "Idempotent replay. The pipeline already had this key."
                    : "Accepted by the pipeline.";
                if (pollNote.Length > 0) message += pollNote;

                return new ApiSubmitResult
                {
                    Kind = ApiSubmitKind.Accepted,
                    StatusCode = postCode,
                    ClaimId = claimId,
                    Status = latestStatus,
                    Message = message.Trim()
                };
            }
            catch (Exception exception) when (exception is HttpRequestException || exception is IOException || exception is TaskCanceledException)
            {
                return Failure(0, ApiSubmitKind.SystemFailure, "The claims API could not be reached. " + exception.Message);
            }
        }

        private static ApiSubmitResult Failure(int statusCode, string kind, string message)
        {
            return new ApiSubmitResult
            {
                Kind = kind,
                StatusCode = statusCode,
                Message = message
            };
        }

        private static string DescribeRejection(int statusCode, string body)
        {
            var message = ReadString(body, "message");
            var errors = ReadErrors(body);
            var text = "The pipeline rejected the claim with HTTP " + statusCode + ".";
            if (message.Length > 0) text += " " + message;
            if (errors.Length > 0) text += " " + errors;
            return text.Trim();
        }

        private static string ReadErrors(string body)
        {
            if (body.Length == 0) return "";
            try
            {
                using var document = JsonDocument.Parse(body);
                if (!document.RootElement.TryGetProperty("errors", out var errors) || errors.ValueKind != JsonValueKind.Array)
                {
                    return "";
                }

                var parts = new System.Collections.Generic.List<string>();
                foreach (var error in errors.EnumerateArray())
                {
                    var field = error.TryGetProperty("field", out var fieldElement) ? fieldElement.GetString() : "";
                    var message = error.TryGetProperty("message", out var messageElement) ? messageElement.GetString() : "";
                    if (!string.IsNullOrWhiteSpace(field) || !string.IsNullOrWhiteSpace(message))
                    {
                        parts.Add((field ?? "body") + ": " + (message ?? ""));
                    }
                }

                return string.Join(" ", parts);
            }
            catch (JsonException)
            {
                return "";
            }
        }

        private static string ReadString(string body, string name)
        {
            if (body.Length == 0) return "";
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                {
                    return value.GetString() ?? "";
                }
            }
            catch (JsonException)
            {
                return "";
            }

            return "";
        }

        private static bool ReadBool(string body, string name)
        {
            if (body.Length == 0) return false;
            try
            {
                using var document = JsonDocument.Parse(body);
                if (document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True) return true;
                if (document.RootElement.TryGetProperty(name, out var falseValue) && falseValue.ValueKind == JsonValueKind.False) return false;
            }
            catch (JsonException)
            {
                return false;
            }

            return false;
        }

        private static string ReadBody(HttpResponseMessage response)
        {
            if (response.Content == null) return "";
            using var stream = response.Content.ReadAsStream();
            using var reader = new StreamReader(stream, Encoding.UTF8);
            return reader.ReadToEnd();
        }

        private static string TrimForMessage(string body)
        {
            var trimmed = (body ?? "").Trim();
            if (trimmed.Length > 300) return trimmed.Substring(0, 300);
            return trimmed;
        }
    }
}
