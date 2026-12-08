using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    public class CreateQueue : CodedWorkflow
    {
        [Workflow]
        public void Execute(string queuePath)
        {
            IntakeQueue.CreateEmpty(queuePath);
            Log("Created an empty local queue at " + queuePath + ".");
        }
    }
}
