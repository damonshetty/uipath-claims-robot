using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// Coded test for status classification. The HTTP conversation itself is exercised by the xUnit suite.
    /// </summary>
    public class ClaimsApiClientTest : CodedWorkflow
    {
        [TestCase]
        public void Execute()
        {
            testing.VerifyExpression(ClaimsApiClient.ClassifyStatus(202) == ApiSubmitKind.Accepted);
            testing.VerifyExpression(ClaimsApiClient.ClassifyStatus(400) == ApiSubmitKind.BusinessRejection);
            testing.VerifyExpression(ClaimsApiClient.ClassifyStatus(409) == ApiSubmitKind.BusinessRejection);
            testing.VerifyExpression(ClaimsApiClient.ClassifyStatus(503) == ApiSubmitKind.SystemFailure);
            testing.VerifyExpression(ClaimsApiClient.ClassifyStatus(408) == ApiSubmitKind.SystemFailure);
            testing.VerifyExpression(RobotConfig.IsPlaceholder("https://example.invalid"));
            testing.VerifyExpression(RobotConfig.UsesForm("Both") && RobotConfig.UsesApi("Both"));
        }
    }
}
