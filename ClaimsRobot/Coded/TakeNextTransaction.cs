using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    public class TakeNextTransaction : CodedWorkflow
    {
        [Workflow]
        public (
            bool Found,
            string Reference,
            string ClaimantId,
            string ClaimType,
            string Amount,
            string ResidencyConfirmed,
            string Flags,
            string EvidenceFileName,
            string EvidenceContentType,
            string DisplayName,
            string IdempotencyKey,
            int RetryCount) Execute(string queuePath)
        {
            var next = IntakeQueue.TakeNext(queuePath);
            if (next == null)
            {
                Log("The local queue has no New items.");
                return (false, "", "", "", "", "", "", "", "", "", "", 0);
            }

            Log("Took queue item " + next.Reference + ". RetryCount=" + next.RetryCount + ".");
            return (
                true,
                next.Reference,
                next.Field("ClaimantId"),
                next.Field("ClaimType"),
                next.Field("Amount"),
                next.Field("ResidencyConfirmed"),
                next.Field("Flags"),
                next.Field("EvidenceFileName"),
                next.Field("EvidenceContentType"),
                next.Field("DisplayName"),
                next.IdempotencyKey,
                next.RetryCount);
        }
    }
}
