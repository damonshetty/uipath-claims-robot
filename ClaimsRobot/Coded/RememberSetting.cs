using System.Collections.Generic;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Adds one Settings or Constants row to the configuration dictionary.
    /// The dictionary is a reference type, so the caller sees the change.
    /// </summary>
    public class RememberSetting : CodedWorkflow
    {
        [Workflow]
        public void Execute(Dictionary<string, string> settings, string name, string value)
        {
            if (string.IsNullOrWhiteSpace(name)) return;
            settings[name.Trim()] = (value ?? "").Trim();
        }
    }
}
