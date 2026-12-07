#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaimsRobot
{
    /// <summary>
    /// One cell-sized field from the input sheet. The names match the columns in Data/Input/Claims.xlsx.
    /// </summary>
    public sealed class ClaimRow
    {
        public string Reference { get; set; } = "";
        public string ClaimantId { get; set; } = "";
        public string ClaimType { get; set; } = "";
        public string AmountText { get; set; } = "";
        public string ResidencyText { get; set; } = "";
        public string FlagsText { get; set; } = "";
        public string EvidenceFileName { get; set; } = "";
        public string EvidenceContentType { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string EvidenceDirectory { get; set; } = "";
    }

    public sealed class FieldError
    {
        public FieldError(string field, string message)
        {
            Field = field;
            Message = message;
        }

        public string Field { get; }
        public string Message { get; }
    }

    /// <summary>
    /// JSON body for POST /claims. Property names are Pascal case in C# and camel case on the wire,
    /// which is the same shape as damonshetty/aws-claims-pipeline.
    /// </summary>
    public sealed class SubmitClaimBody
    {
        public string ClaimantId { get; set; } = "";
        public string ClaimType { get; set; } = "";
        public decimal Amount { get; set; }
        public bool ResidencyConfirmed { get; set; }
        public List<string> Flags { get; set; } = new List<string>();
        public EvidenceBody Evidence { get; set; } = new EvidenceBody();
    }

    public sealed class EvidenceBody
    {
        public string FileName { get; set; } = "";
        public string ContentType { get; set; } = "";
        public string ContentBase64 { get; set; } = "";
    }

    public sealed class ClaimValidation
    {
        public bool IsValid { get; set; }
        public bool EnvironmentFailure { get; set; }
        public List<FieldError> Errors { get; set; } = new List<FieldError>();
        public string Summary { get; set; } = "";
        public string PayloadJson { get; set; } = "";
        public string IdempotencyKey { get; set; } = "";
        public bool ResidencyConfirmed { get; set; }
        public SubmitClaimBody? Body { get; set; }

        public static ClaimValidation Invalid(IEnumerable<FieldError> errors)
        {
            var list = errors.ToList();
            return new ClaimValidation
            {
                IsValid = false,
                Errors = list,
                Summary = string.Join(" ", list.Select(error => error.Field + ": " + error.Message))
            };
        }
    }

    /// <summary>
    /// Rules the robot applies before it types into the legacy form or calls the API.
    /// They mirror the pipeline's submit validation. They are not a benefit calculation,
    /// and they do not decide approve versus refer. That decision stays in the pipeline.
    /// </summary>
    public static class ClaimRules
    {
        public const decimal AbsoluteMaxAmountGbp = 100000m;
        public const int EvidenceMaxBytes = 1048576;

        public static readonly string[] ClaimTypes = { "standard", "complex", "appeal" };
        public static readonly string[] ClaimFlags = { "vulnerable", "safeguarding", "appeal", "high_value" };
        public static readonly string[] EvidenceContentTypes = { "application/pdf", "image/jpeg", "image/png" };

        public static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never
        };

        public static ClaimValidation Validate(ClaimRow row)
        {
            if (row == null) throw new ArgumentNullException(nameof(row));

            var errors = new List<FieldError>();
            var idempotencyKey = IdempotencyKeyFor(row.Reference);
            if (idempotencyKey.Length == 0)
            {
                errors.Add(new FieldError(
                    "Reference",
                    "Reference is required and must produce an idempotency key of 8 to 128 letters, numbers, dots, underscores, colons, or hyphens."));
            }

            var claimantId = (row.ClaimantId ?? "").Trim();
            if (claimantId.Length < 4 || claimantId.Length > 64 || !IsClaimantId(claimantId))
            {
                errors.Add(new FieldError(
                    "claimantId",
                    "claimantId must be 4 to 64 characters of letters, numbers, or hyphens."));
            }

            var claimType = (row.ClaimType ?? "").Trim();
            if (!ClaimTypes.Contains(claimType))
            {
                errors.Add(new FieldError("claimType", "claimType must be one of: standard, complex, appeal."));
            }

            decimal amount = 0m;
            var amountText = (row.AmountText ?? "").Trim();
            if (!TryParseAmount(amountText, out amount) || amount <= 0m || amount > AbsoluteMaxAmountGbp || !HasAtMostTwoDecimalPlaces(amount))
            {
                errors.Add(new FieldError(
                    "amount",
                    "amount must be greater than 0, at most 100000, with at most two decimal places. Use a dot, for example 15.50."));
            }

            if (!TryParseResidency(row.ResidencyText, out var residency))
            {
                errors.Add(new FieldError(
                    "residencyConfirmed",
                    "residencyConfirmed must be true or false."));
            }

            var flags = new List<string>();
            if (!TryParseFlags(row.FlagsText, flags, errors))
            {
                flags.Clear();
            }

            string? safeFileName = SafeEvidenceFileName(row.EvidenceFileName);
            if (safeFileName == null)
            {
                errors.Add(new FieldError(
                    "evidence.fileName",
                    "fileName must be a single safe file name, without a path."));
            }

            var contentType = (row.EvidenceContentType ?? "").Trim();
            if (!EvidenceContentTypes.Contains(contentType))
            {
                errors.Add(new FieldError(
                    "evidence.contentType",
                    "contentType must be one of: application/pdf, image/jpeg, image/png."));
            }

            byte[]? bytes = null;
            var directory = row.EvidenceDirectory ?? "";
            if (safeFileName != null)
            {
                if (directory.Length == 0 || !Directory.Exists(directory))
                {
                    var failure = ClaimValidation.Invalid(new[]
                    {
                        new FieldError(
                            "evidenceDirectory",
                            "The evidence folder was not found at '" + directory + "'. This is an environment problem, so the robot will retry it as a system exception.")
                    });
                    failure.EnvironmentFailure = true;
                    failure.IdempotencyKey = idempotencyKey;
                    return failure;
                }

                var fullPath = Path.Combine(directory, safeFileName);
                if (!File.Exists(fullPath))
                {
                    errors.Add(new FieldError(
                        "evidence.fileName",
                        "The evidence file '" + safeFileName + "' is not in the evidence folder."));
                }
                else
                {
                    bytes = File.ReadAllBytes(fullPath);
                    if (bytes.Length == 0)
                    {
                        errors.Add(new FieldError("evidence.contentBase64", "The evidence file is empty."));
                    }
                    else if (bytes.Length > EvidenceMaxBytes)
                    {
                        errors.Add(new FieldError(
                            "evidence.contentBase64",
                            "The evidence file must be at most 1048576 bytes."));
                    }
                }
            }

            if (errors.Count > 0 || bytes == null || safeFileName == null)
            {
                var invalid = ClaimValidation.Invalid(errors);
                invalid.IdempotencyKey = idempotencyKey;
                return invalid;
            }

            var body = new SubmitClaimBody
            {
                ClaimantId = claimantId,
                ClaimType = claimType,
                Amount = amount,
                ResidencyConfirmed = residency,
                Flags = flags,
                Evidence = new EvidenceBody
                {
                    FileName = safeFileName,
                    ContentType = contentType,
                    ContentBase64 = Convert.ToBase64String(bytes)
                }
            };

            return new ClaimValidation
            {
                IsValid = true,
                ResidencyConfirmed = residency,
                IdempotencyKey = idempotencyKey,
                Body = body,
                PayloadJson = JsonSerializer.Serialize(body, JsonOptions),
                Summary = ""
            };
        }

        public static string IdempotencyKeyFor(string? reference)
        {
            var trimmed = (reference ?? "").Trim();
            if (trimmed.Length == 0) return "";
            var key = "excel-" + trimmed;
            if (key.Length < 8 || key.Length > 128) return "";
            foreach (var character in key)
            {
                var allowed = (character >= 'A' && character <= 'Z')
                    || (character >= 'a' && character <= 'z')
                    || (character >= '0' && character <= '9')
                    || character == '.'
                    || character == '_'
                    || character == ':'
                    || character == '-';
                if (!allowed) return "";
            }

            return key;
        }

        public static bool TryParseResidency(string? text, out bool value)
        {
            var trimmed = (text ?? "").Trim();
            if (trimmed.Equals("true", StringComparison.OrdinalIgnoreCase) || trimmed == "1" || trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                value = true;
                return true;
            }

            if (trimmed.Equals("false", StringComparison.OrdinalIgnoreCase) || trimmed == "0" || trimmed.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                value = false;
                return true;
            }

            value = false;
            return false;
        }

        public static bool TryParseAmount(string text, out decimal amount)
        {
            return decimal.TryParse(
                text,
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite,
                CultureInfo.InvariantCulture,
                out amount);
        }

        public static bool HasAtMostTwoDecimalPlaces(decimal amount)
        {
            var scaled = amount * 100m;
            return scaled == decimal.Truncate(scaled);
        }

        /// <summary>
        /// Keeps a single path segment of letters, numbers, dots, underscores, and hyphens.
        /// The pipeline uses the same idea so a file name cannot carry a path.
        /// </summary>
        public static string? SafeEvidenceFileName(string? fileName)
        {
            var trimmed = (fileName ?? "").Trim().Replace('\\', '/');
            var baseName = trimmed.Split('/').LastOrDefault() ?? "";
            if (baseName.Length == 0 || baseName.Length > 128) return null;
            if (baseName.Contains("..", StringComparison.Ordinal)) return null;
            if (!char.IsLetterOrDigit(baseName[0])) return null;
            foreach (var character in baseName)
            {
                var allowed = char.IsLetterOrDigit(character) || character == '.' || character == '_' || character == '-';
                if (!allowed) return null;
            }

            return baseName;
        }

        private static bool IsClaimantId(string value)
        {
            foreach (var character in value)
            {
                if (!char.IsLetterOrDigit(character) && character != '-') return false;
            }

            return true;
        }

        private static bool TryParseFlags(string? text, List<string> flags, List<FieldError> errors)
        {
            var trimmed = (text ?? "").Trim();
            if (trimmed.Length == 0) return true;

            var parts = trimmed.Split(new[] { ',', ';' }, StringSplitOptions.None);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var ok = true;
            for (var index = 0; index < parts.Length; index++)
            {
                var flag = parts[index].Trim();
                if (flag.Length == 0)
                {
                    errors.Add(new FieldError("flags[" + index + "]", "Flags must not contain an empty entry."));
                    ok = false;
                    continue;
                }

                if (!ClaimFlags.Contains(flag))
                {
                    errors.Add(new FieldError(
                        "flags[" + index + "]",
                        "Each flag must be one of: vulnerable, safeguarding, appeal, high_value."));
                    ok = false;
                    continue;
                }

                if (!seen.Add(flag))
                {
                    errors.Add(new FieldError("flags[" + index + "]", "Duplicate flag \"" + flag + "\"."));
                    ok = false;
                    continue;
                }

                flags.Add(flag);
            }

            return ok;
        }
    }
}
