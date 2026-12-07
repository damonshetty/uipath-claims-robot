using System.Collections.Generic;
using System.IO;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Coded test for the local queue. Orchestrator is not required.
    /// A system exception is retried. A business exception is not.
    /// </summary>
    public class IntakeQueueTest : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            var path = Path.Combine(Path.GetTempPath(), "claims-robot-queue-test", System.Guid.NewGuid().ToString("N") + ".json");
            IntakeQueue.CreateEmpty(path);
            IntakeQueue.AppendCells(path, Row("ROW-001", "CLM-1001"));

            var first = IntakeQueue.TakeNext(path);
            testing.VerifyExpression(first != null && first.Reference == "ROW-001");
            IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeSystem, "browser closed", "", "", "", 2);
            var retry = IntakeQueue.TakeNext(path);
            testing.VerifyExpression(retry != null && retry.RetryCount == 1);

            IntakeQueue.Complete(path, "ROW-001", IntakeQueue.OutcomeBusiness, "claimantId is too short", "", "", "", 2);
            var failed = false;
            foreach (var item in IntakeQueue.ReadAll(path))
            {
                if (item.Reference == "ROW-001" && item.Status == IntakeQueue.StatusFailed && item.ExceptionType == IntakeQueue.OutcomeBusiness)
                {
                    failed = true;
                }
            }

            testing.VerifyExpression(failed);
            File.Delete(path);
        }

        private static Dictionary<string, string> Row(string reference, string claimantId)
        {
            return new Dictionary<string, string>
            {
                ["Reference"] = reference,
                ["ClaimantId"] = claimantId,
                ["ClaimType"] = "standard",
                ["Amount"] = "10",
                ["ResidencyConfirmed"] = "true",
                ["Flags"] = "",
                ["EvidenceFileName"] = "statement.pdf",
                ["EvidenceContentType"] = "application/pdf",
                ["DisplayName"] = "Test Claimant"
            };
        }
    }
}
