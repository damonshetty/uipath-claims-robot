using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Validation and JSON mapping for one claim. The workflow returns the problem text.
    /// Process.xaml throws the business or system exception, so the REFramework catch can see the type.
    /// </summary>
    public class ValidateClaim : CodedWorkflow
    {
        [Workflow]
        public (string Errors, bool EnvironmentFailure, string PayloadJson, string IdempotencyKey, bool ResidencyConfirmed) Execute(
            string reference,
            string claimantId,
            string claimType,
            string amount,
            string residencyConfirmed,
            string flags,
            string evidenceFileName,
            string evidenceContentType,
            string evidenceDirectory)
        {
            var result = ClaimRules.Validate(new ClaimRow
            {
                Reference = reference ?? "",
                ClaimantId = claimantId ?? "",
                ClaimType = claimType ?? "",
                AmountText = amount ?? "",
                ResidencyText = residencyConfirmed ?? "",
                FlagsText = flags ?? "",
                EvidenceFileName = evidenceFileName ?? "",
                EvidenceContentType = evidenceContentType ?? "",
                EvidenceDirectory = evidenceDirectory ?? ""
            });

            if (!result.IsValid)
            {
                Log(result.EnvironmentFailure
                    ? "Environment problem for " + reference + ". " + result.Summary
                    : "Business validation failed for " + reference + ". " + result.Summary);
            }

            return (result.Summary, result.EnvironmentFailure, result.PayloadJson, result.IdempotencyKey, result.ResidencyConfirmed);
        }
    }
}
