using System.IO;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Coded test case for Studio Test Explorer. The same rules are covered by the xUnit project,
    /// which is what runs in GitHub Actions. This file runs only inside Studio.
    /// </summary>
    public class ClaimRulesTest : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var directory = Path.Combine(Path.GetTempPath(), "claims-robot-coded-test");
            Directory.CreateDirectory(directory);
            var evidence = Path.Combine(directory, "statement.pdf");
            File.WriteAllBytes(evidence, System.Text.Encoding.ASCII.GetBytes("%PDF-1.1\n"));

            var valid = ClaimRules.Validate(new ClaimRow
            {
                Reference = "ROW-001",
                ClaimantId = "CLM-1001",
                ClaimType = "standard",
                AmountText = "80.00",
                ResidencyText = "true",
                FlagsText = "",
                EvidenceFileName = "statement.pdf",
                EvidenceContentType = "application/pdf",
                EvidenceDirectory = directory
            });
            testing.VerifyExpression(valid.IsValid);
            testing.VerifyExpression(valid.IdempotencyKey == "excel-ROW-001");
            testing.VerifyExpression(valid.PayloadJson.Contains("\"claimantId\":\"CLM-1001\""));

            var rejected = ClaimRules.Validate(new ClaimRow
            {
                Reference = "ROW-007",
                ClaimantId = "AB",
                ClaimType = "urgent",
                AmountText = "0",
                ResidencyText = "maybe",
                FlagsText = "not_a_flag",
                EvidenceFileName = "../secret.pdf",
                EvidenceContentType = "text/plain",
                EvidenceDirectory = directory
            });
            testing.VerifyExpression(!rejected.IsValid);
            testing.VerifyExpression(!rejected.EnvironmentFailure);
        }
    }
}
