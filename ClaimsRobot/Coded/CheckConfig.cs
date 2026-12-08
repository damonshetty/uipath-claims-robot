using System.Collections.Generic;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Loads nothing from Orchestrator. It checks Config.xlsx and resolves paths.
    /// A production robot would call Get Asset for ClaimsApiBaseUrl before this step.
    /// </summary>
    public class CheckConfig : CodedWorkflow
    {
        [Workflow]
        public void Execute(Dictionary<string, string> settings, string projectFolder, bool resetQueue)
        {
            RobotConfig.Apply(settings, projectFolder);
            if (resetQueue)
            {
                IntakeQueue.DeleteIfExists(settings["QueueFile"]);
                Log("Starting a fresh queue. Any previous local queue file was removed.");
            }

            Log("Configuration loaded. SubmissionMode=" + settings["SubmissionMode"]
                + ". ApiBaseUrl is read from Config.xlsx. Orchestrator asset ClaimsApiBaseUrl is not connected in this learning project.");
        }
    }
}
