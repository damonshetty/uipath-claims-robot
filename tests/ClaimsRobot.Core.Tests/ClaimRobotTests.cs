using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using ClaimsRobot;
using Xunit;

namespace ClaimsRobot.Core.Tests;

public class ClaimRulesTests
{
    [Fact]
    public void Valid_row_matches_the_pipeline_json_shape()
    {
        var directory = EvidenceDirectory();
        var result = ClaimRules.Validate(Sample(directory, "ROW-001", "CLM-1001", "standard", "80.00", "true", "", "statement.pdf"));

        Assert.True(result.IsValid, result.Summary);
        Assert.Equal("excel-ROW-001", result.IdempotencyKey);
        Assert.True(result.ResidencyConfirmed);
        using var document = JsonDocument.Parse(result.PayloadJson);
        var root = document.RootElement;
        Assert.Equal("CLM-1001", root.GetProperty("claimantId").GetString());
        Assert.Equal("standard", root.GetProperty("claimType").GetString());
        Assert.Equal(80.00m, root.GetProperty("amount").GetDecimal());
        Assert.True(root.GetProperty("residencyConfirmed").GetBoolean());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("flags").ValueKind);
        Assert.Equal(0, root.GetProperty("flags").GetArrayLength());
        Assert.Equal("statement.pdf", root.GetProperty("evidence").GetProperty("fileName").GetString());
        Assert.Equal("application/pdf", root.GetProperty("evidence").GetProperty("contentType").GetString());
        var bytes = Convert.FromBase64String(root.GetProperty("evidence").GetProperty("contentBase64").GetString()!);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(bytes));
    }

    [Theory]
    [InlineData("AB", "standard", "10", "true", "", "statement.pdf", "application/pdf", "claimantId")]
    [InlineData("CLM-1008", "urgent", "10", "true", "", "statement.pdf", "application/pdf", "claimType")]
    [InlineData("CLM-1009", "standard", "0", "true", "", "statement.pdf", "application/pdf", "amount")]
    [InlineData("CLM-1010", "standard", "12.345", "true", "", "statement.pdf", "application/pdf", "amount")]
    [InlineData("CLM-1011", "standard", "30", "true", "not_a_flag", "statement.pdf", "application/pdf", "flags[0]")]
    [InlineData("CLM-1012", "standard", "22", "true", "vulnerable,vulnerable", "statement.pdf", "application/pdf", "flags[1]")]
    [InlineData("CLM-1013", "standard", "22", "true", "", "missing.pdf", "application/pdf", "evidence.fileName")]
    [InlineData("CLM-1014", "standard", "22", "true", "", "../secret.pdf", "application/pdf", "evidence.fileName")]
    [InlineData("CLM-1015", "standard", "22", "maybe", "", "statement.pdf", "application/pdf", "residencyConfirmed")]
    [InlineData("CLM-1016", "standard", "100000.01", "true", "", "statement.pdf", "application/pdf", "amount")]
    public void Rejects_bad_input_as_a_business_problem(string claimantId, string claimType, string amount, string residency, string flags, string fileName, string contentType, string field)
    {
        var result = ClaimRules.Validate(Sample(EvidenceDirectory(), "ROW-100", claimantId, claimType, amount, residency, flags, fileName, contentType));

        Assert.False(result.IsValid);
        Assert.False(result.EnvironmentFailure);
        Assert.Contains(result.Errors, error => error.Field == field);
    }

    [Fact]
    public void Missing_evidence_folder_is_an_environment_failure()
    {
        var result = ClaimRules.Validate(Sample(Path.Combine(Path.GetTempPath(), "claims-robot-missing-" + Guid.NewGuid().ToString("N")), "ROW-001", "CLM-1001", "standard", "10", "true", "", "statement.pdf"));

        Assert.False(result.IsValid);
        Assert.True(result.EnvironmentFailure);
    }

    [Fact]
    public void Boundary_amounts_and_flags_follow_the_pipeline()
    {
        var directory = EvidenceDirectory();
        Assert.True(ClaimRules.Validate(Sample(directory, "ROW-201", "CLM-2001", "standard", "0.01", "yes", "", "statement.pdf")).IsValid);
        Assert.True(ClaimRules.Validate(Sample(directory, "ROW-202", "CLM-2002", "appeal", "100000", "false", "safeguarding, high_value", "statement.pdf")).IsValid);
        var flagged = ClaimRules.Validate(Sample(directory, "ROW-203", "CLM-2003", "complex", "40", "TRUE", "vulnerable", "statement.pdf"));
        Assert.True(flagged.IsValid);
        Assert.Equal("vulnerable", flagged.Body!.Flags.Single());
    }

    private static ClaimRow Sample(string directory, string reference, string claimantId, string claimType, string amount, string residency, string flags, string fileName, string contentType = "application/pdf")
    {
        return new ClaimRow
        {
            Reference = reference,
            ClaimantId = claimantId,
            ClaimType = claimType,
            AmountText = amount,
            ResidencyText = residency,
            FlagsText = flags,
            EvidenceFileName = fileName,
            EvidenceContentType = contentType,
            EvidenceDirectory = directory,
            DisplayName = "Test Claimant"
        };
    }

    private static string EvidenceDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "claims-robot-evidence");
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, "statement.pdf"), Encoding.ASCII.GetBytes("%PDF-1.1\n"));
        return directory;
    }
}

public class IntakeQueueTests
{
    [Fact]
    public void System_exception_retries_then_fails_and_business_exception_does_not()
    {
        var path = TempQueue();
        IntakeQueue.CreateEmpty(path);
        IntakeQueue.AppendCells(path, Row("ROW-001"));
        IntakeQueue.AppendCells(path, Row("ROW-002"));

        var first = IntakeQueue.TakeNext(path);
        Assert.Equal("ROW-001", first!.Reference);
        IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeSystem, "edge closed", "", "", "", 2);
        Assert.Equal(1, IntakeQueue.ReadAll(path).Single(item => item.Reference == "ROW-001").RetryCount);
        Assert.Equal(IntakeQueue.StatusNew, IntakeQueue.ReadAll(path).Single(item => item.Reference == "ROW-001").Status);

        Assert.Equal("ROW-001", IntakeQueue.TakeNext(path)!.Reference);
        IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeSystem, "edge closed again", "", "", "", 2);
        Assert.Equal("ROW-001", IntakeQueue.TakeNext(path)!.Reference);
        IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeSystem, "gave up", "", "", "", 2);
        var failed = IntakeQueue.ReadAll(path).Single(item => item.Reference == "ROW-001");
        Assert.Equal(IntakeQueue.StatusFailed, failed.Status);
        Assert.Equal(IntakeQueue.OutcomeSystem, failed.ExceptionType);
        Assert.Equal(3, failed.RetryCount);

        var second = IntakeQueue.TakeNext(path);
        Assert.Equal("ROW-002", second!.Reference);
        IntakeQueue.Complete(path, "ROW-002", IntakeQueue.OutcomeBusiness, "claim type is not allowed", "", "", "", 2);
        var business = IntakeQueue.ReadAll(path).Single(item => item.Reference == "ROW-002");
        Assert.Equal(IntakeQueue.StatusFailed, business.Status);
        Assert.Equal(IntakeQueue.OutcomeBusiness, business.ExceptionType);
        Assert.Equal(0, business.RetryCount);
        Assert.Null(IntakeQueue.TakeNext(path));
    }

    [Fact]
    public void Blank_and_duplicate_references_are_failed_at_dispatch()
    {
        var path = TempQueue();
        IntakeQueue.AppendCells(path, Row("ROW-001"));
        IntakeQueue.AppendCells(path, Row("ROW-001"));
        IntakeQueue.AppendCells(path, Row(""));
        IntakeQueue.AppendCells(path, new Dictionary<string, string>());

        var items = IntakeQueue.ReadAll(path);
        Assert.Equal(3, items.Count);
        Assert.Equal(IntakeQueue.StatusNew, items[0].Status);
        Assert.Contains("Duplicate", items[1].Message);
        Assert.Equal(IntakeQueue.OutcomeBusiness, items[1].ExceptionType);
        Assert.StartsWith("MISSING-", items[2].Reference);
        Assert.Equal("Reference is required.", items[2].Message);
    }

    [Fact]
    public void Legacy_reference_survives_a_later_system_failure()
    {
        var path = TempQueue();
        IntakeQueue.AppendCells(path, Row("ROW-001"));
        IntakeQueue.TakeNext(path);
        IntakeQueue.RememberLegacy(path, "ROW-001", "LEG-ROW-001", "recorded");
        IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeSystem, "API timed out", "", "", "", 2);

        var item = IntakeQueue.ReadAll(path).Single();
        Assert.Equal("LEG-ROW-001", item.LegacyReference);
        Assert.Equal(IntakeQueue.StatusNew, item.Status);
        Assert.Equal("API timed out", item.Message);
    }

    [Fact]
    public void Results_table_uses_the_queue_columns()
    {
        var path = TempQueue();
        IntakeQueue.AppendCells(path, Row("ROW-001"));
        var item = IntakeQueue.TakeNext(path)!;
        IntakeQueue.Complete(path, item.Reference, IntakeQueue.OutcomeSuccess, "Accepted by the pipeline.", "claim-1", "accepted", "LEG-ROW-001", 2);
        var table = ResultsTable.FromQueueFile(path);
        Assert.Equal(ResultsTable.Columns, table.Columns.Cast<System.Data.DataColumn>().Select(column => column.ColumnName));
        Assert.Equal("claim-1", table.Rows[0]["ClaimId"]);
        Assert.Equal("Successful", table.Rows[0]["QueueStatus"]);
        var csv = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".csv");
        ResultsTable.WriteCsv(csv, table);
        Assert.Contains("claim-1", File.ReadAllText(csv));
    }

    private static string TempQueue()
    {
        var directory = Path.Combine(Path.GetTempPath(), "claims-robot-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "transactions.json");
    }

    private static Dictionary<string, string> Row(string reference)
    {
        return new Dictionary<string, string>
        {
            ["Reference"] = reference,
            ["ClaimantId"] = "CLM-1001",
            ["ClaimType"] = "standard",
            ["Amount"] = "80.00",
            ["ResidencyConfirmed"] = "true",
            ["Flags"] = "",
            ["EvidenceFileName"] = "statement.pdf",
            ["EvidenceContentType"] = "application/pdf",
            ["DisplayName"] = "Test Claimant 1001"
        };
    }
}

public class ClaimsApiClientTests
{
    [Fact]
    public void Posts_the_idempotency_header_and_reads_the_later_status()
    {
        var handler = new ScriptedHandler();
        handler.Enqueue(HttpStatusCode.Accepted, """{"claimId":"8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f","status":"accepted","idempotentReplay":false,"statusUrl":"/claims/8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f"}""");
        handler.Enqueue(HttpStatusCode.NotFound, """{"message":"Claim not found.","claimId":"8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f"}""");
        handler.Enqueue(HttpStatusCode.OK, """{"claimId":"8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f","status":"pending_review","claimantId":"CLM-1002","amount":900}""");
        var client = new ClaimsApiClient(handler, _ => { });

        var result = client.Submit(new ApiSubmitRequest
        {
            ApiBaseUrl = "https://example.test/prod/",
            IdempotencyKey = "excel-ROW-002",
            BodyJson = """{"claimantId":"CLM-1002"}""",
            PollAttempts = 2,
            PollInterval = TimeSpan.FromMilliseconds(1)
        });

        Assert.Equal(ApiSubmitKind.Accepted, result.Kind);
        Assert.Equal("8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f", result.ClaimId);
        Assert.Equal("pending_review", result.Status);
        Assert.Equal("POST", handler.Calls[0].Method);
        Assert.Equal("https://example.test/prod/claims", handler.Calls[0].Url);
        Assert.Equal("excel-ROW-002", handler.Calls[0].IdempotencyKey);
        Assert.Equal("GET", handler.Calls[2].Method);
        Assert.EndsWith("/claims/8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f", handler.Calls[2].Url);
    }

    [Fact]
    public void A_validation_response_is_a_business_rejection()
    {
        var handler = new ScriptedHandler();
        handler.Enqueue(HttpStatusCode.BadRequest, """{"message":"The claim was not accepted","errors":[{"field":"claimantId","message":"claimantId must be 4 to 64 characters of letters, numbers, or hyphens."}]}""");
        var result = new ClaimsApiClient(handler, _ => { }).Submit(Request());

        Assert.Equal(ApiSubmitKind.BusinessRejection, result.Kind);
        Assert.Contains("claimantId", result.Message);
    }

    [Fact]
    public void A_conflict_is_not_retried_and_a_503_is_a_system_failure()
    {
        Assert.Equal(ApiSubmitKind.BusinessRejection, ClaimsApiClient.ClassifyStatus(409));
        Assert.Equal(ApiSubmitKind.SystemFailure, ClaimsApiClient.ClassifyStatus(503));

        var handler = new ScriptedHandler();
        handler.Enqueue(HttpStatusCode.ServiceUnavailable, """{"message":"The claim was stored but could not be queued.","claimId":"abc"}""");
        var result = new ClaimsApiClient(handler, _ => { }).Submit(Request());
        Assert.Equal(ApiSubmitKind.SystemFailure, result.Kind);
        Assert.Equal(503, result.StatusCode);
    }

    [Fact]
    public void An_accepted_claim_is_kept_when_the_status_read_fails()
    {
        var handler = new ScriptedHandler();
        handler.Enqueue(HttpStatusCode.Accepted, """{"claimId":"8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f","status":"accepted","idempotentReplay":true}""");
        handler.Enqueue(HttpStatusCode.InternalServerError, """{"message":"The claim could not be read."}""");
        var result = new ClaimsApiClient(handler, _ => { }).Submit(Request());

        Assert.Equal(ApiSubmitKind.Accepted, result.Kind);
        Assert.Equal("accepted", result.Status);
        Assert.Contains("Idempotent replay", result.Message);
        Assert.Contains("500", result.Message);
    }

    private static ApiSubmitRequest Request()
    {
        return new ApiSubmitRequest
        {
            ApiBaseUrl = "https://example.test/prod",
            IdempotencyKey = "excel-ROW-001",
            BodyJson = "{}",
            PollAttempts = 1,
            PollInterval = TimeSpan.Zero
        };
    }

    private sealed class ScriptedHandler : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
        public List<CapturedCall> Calls { get; } = new();

        public void Enqueue(HttpStatusCode status, string body) => _responses.Enqueue((status, body));

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var idempotency = request.Headers.TryGetValues("Idempotency-Key", out var values) ? values.Single() : "";
            Calls.Add(new CapturedCall(request.Method.Method, request.RequestUri!.ToString(), idempotency));
            var next = _responses.Dequeue();
            return new HttpResponseMessage(next.Status)
            {
                Content = new StringContent(next.Body, Encoding.UTF8, "application/json")
            };
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(Send(request, cancellationToken));
        }
    }

    private sealed record CapturedCall(string Method, string Url, string IdempotencyKey);
}

public class RobotConfigTests
{
    [Fact]
    public void Legacy_form_mode_accepts_the_placeholder_api_url()
    {
        var folder = TempProject();
        var settings = Settings(folder);
        settings["SubmissionMode"] = "LegacyForm";
        settings["ApiBaseUrl"] = "https://example.invalid";

        RobotConfig.Apply(settings, folder);

        Assert.Equal("LegacyForm", settings["SubmissionMode"]);
        Assert.StartsWith("file:", settings["LegacyFormUrl"]);
        Assert.True(File.Exists(settings["InputFile"]));
    }

    [Fact]
    public void Api_mode_refuses_the_placeholder_url()
    {
        var folder = TempProject();
        var settings = Settings(folder);
        settings["SubmissionMode"] = "Api";
        settings["ApiBaseUrl"] = "https://example.invalid";

        var error = Assert.Throws<InvalidOperationException>(() => RobotConfig.Apply(settings, folder));
        Assert.Contains("placeholder", error.Message);
    }

    private static Dictionary<string, string> Settings(string folder)
    {
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SubmissionMode"] = "LegacyForm",
            ["ApiBaseUrl"] = "https://example.invalid",
            ["MaxRetryNumber"] = "2",
            ["MaxConsecutiveSystemExceptions"] = "3",
            ["InputFile"] = "Data/Input/Claims.xlsx",
            ["InputSheet"] = "Claims",
            ["OutputFile"] = "Data/Output/ClaimsResults.xlsx",
            ["OutputSheet"] = "Results",
            ["QueueFile"] = "Data/Queue/transactions.json",
            ["EvidenceDirectory"] = "Data/Evidence",
            ["LegacyFormRelativePath"] = "legacy-form/index.html",
            ["StatusPollAttempts"] = "2",
            ["StatusPollIntervalSeconds"] = "0"
        };
    }

    private static string TempProject()
    {
        var folder = Path.Combine(Path.GetTempPath(), "claims-robot-config", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "Data", "Input"));
        Directory.CreateDirectory(Path.Combine(folder, "Data", "Evidence"));
        Directory.CreateDirectory(Path.Combine(folder, "legacy-form"));
        File.WriteAllText(Path.Combine(folder, "Data", "Input", "Claims.xlsx"), "not a real workbook");
        File.WriteAllText(Path.Combine(folder, "legacy-form", "index.html"), "<html></html>");
        return folder;
    }
}

public class SampleWorkbookTests
{
    [Fact]
    public void Sample_claims_match_the_rules_and_the_config_is_the_offline_default()
    {
        var root = RepoRoot();
        var settings = WorkbookReader.ReadSheet(Path.Combine(root, "ClaimsRobot", "Data", "Config.xlsx"), "Settings")
            .ToDictionary(row => row["Name"], row => row["Value"], StringComparer.OrdinalIgnoreCase);
        Assert.Equal("LegacyForm", settings["SubmissionMode"]);
        Assert.Equal("https://example.invalid", settings["ApiBaseUrl"]);
        Assert.Equal("2", settings["MaxRetryNumber"]);

        var assets = WorkbookReader.ReadSheet(Path.Combine(root, "ClaimsRobot", "Data", "Config.xlsx"), "Assets");
        Assert.Contains(assets, row => row["Name"] == "ApiBaseUrl" && row["Asset"] == "ClaimsApiBaseUrl");

        var claims = WorkbookReader.ReadSheet(Path.Combine(root, "ClaimsRobot", "Data", "Input", "Claims.xlsx"), "Claims");
        var evidence = Path.Combine(root, "ClaimsRobot", "Data", "Evidence");
        var valid = new HashSet<string> { "ROW-001", "ROW-002", "ROW-003", "ROW-004", "ROW-005", "ROW-006" };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in claims)
        {
            var reference = row["Reference"];
            if (string.IsNullOrWhiteSpace(reference) || !seen.Add(reference)) continue;
            var result = ClaimRules.Validate(new ClaimRow
            {
                Reference = reference,
                ClaimantId = row["ClaimantId"],
                ClaimType = row["ClaimType"],
                AmountText = row["Amount"],
                ResidencyText = row["ResidencyConfirmed"],
                FlagsText = row["Flags"],
                EvidenceFileName = row["EvidenceFileName"],
                EvidenceContentType = row["EvidenceContentType"],
                EvidenceDirectory = evidence
            });
            Assert.Equal(valid.Contains(reference), result.IsValid);
        }

        Assert.Contains(claims, row => string.IsNullOrWhiteSpace(row["Reference"]));
        Assert.Equal(2, claims.Count(row => row["Reference"] == "ROW-001"));
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "ClaimsRobot", "project.json"))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not find the repository root from the test output directory.");
    }
}
