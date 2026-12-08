using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Stores the legacy form reference on the in-progress item before a later API call.
    /// If the API then fails, the reference is still in the queue file.
    /// </summary>
    public class RememberLegacyResult : CodedWorkflow
    {
        [Workflow]
        public void Execute(string queuePath, string reference, string legacyReference, string legacyStatus)
        {
            IntakeQueue.RememberLegacy(queuePath, reference, legacyReference, legacyStatus);
            Log("Legacy form recorded " + (legacyReference ?? "") + " for " + reference + ".");
        }
    }
}
