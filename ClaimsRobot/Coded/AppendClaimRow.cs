using System.Collections.Generic;
using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    public class AppendClaimRow : CodedWorkflow
    {
        [Workflow]
        public void Execute(
            string queuePath,
            string reference,
            string claimantId,
            string claimType,
            string amount,
            string residencyConfirmed,
            string flags,
            string evidenceFileName,
            string evidenceContentType,
            string displayName)
        {
            var cells = new Dictionary<string, string>
            {
                ["Reference"] = reference ?? "",
                ["ClaimantId"] = claimantId ?? "",
                ["ClaimType"] = claimType ?? "",
                ["Amount"] = amount ?? "",
                ["ResidencyConfirmed"] = residencyConfirmed ?? "",
                ["Flags"] = flags ?? "",
                ["EvidenceFileName"] = evidenceFileName ?? "",
                ["EvidenceContentType"] = evidenceContentType ?? "",
                ["DisplayName"] = displayName ?? ""
            };
            IntakeQueue.AppendCells(queuePath, cells);
        }
    }
}
