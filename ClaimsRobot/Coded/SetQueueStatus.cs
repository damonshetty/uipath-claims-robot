using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    public class SetQueueStatus : CodedWorkflow
    {
        [Workflow]
        public void Execute(
            string queuePath,
            string reference,
            string outcome,
            string message,
            string claimId,
            string claimStatus,
            string legacyReference,
            int maxRetryNumber)
        {
            IntakeQueue.Complete(queuePath, reference, outcome, message, claimId, claimStatus, legacyReference, maxRetryNumber);
            Log("Set queue status for " + reference + " to " + outcome + ".");
        }
    }
}
