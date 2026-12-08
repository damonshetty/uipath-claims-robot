using UiPath.CodedWorkflows;

namespace ClaimsRobot
{
    /// <summary>
    /// HTTP call to the AWS claims pipeline. Kind is Accepted, BusinessRejection, or SystemFailure.
    /// The XAML layer turns that into the exception type. Evidence bytes are not written to the log.
    /// </summary>
    public class SubmitClaimToApi : CodedWorkflow
    {
        [Workflow]
        public (string Kind, string ClaimId, string Status, string Message) Execute(
            string apiBaseUrl,
            string payloadJson,
            string idempotencyKey,
            int pollAttempts,
            int pollIntervalSeconds)
        {
            var handler = new System.Net.Http.HttpClientHandler();
            var client = new ClaimsApiClient(handler);
            var result = client.Submit(new ApiSubmitRequest
            {
                ApiBaseUrl = apiBaseUrl ?? "",
                BodyJson = payloadJson ?? "",
                IdempotencyKey = idempotencyKey ?? "",
                PollAttempts = pollAttempts,
                PollInterval = System.TimeSpan.FromSeconds(pollIntervalSeconds < 0 ? 0 : pollIntervalSeconds)
            });

            Log("POST /claims kind=" + result.Kind + " statusCode=" + result.StatusCode
                + " claimId=" + result.ClaimId + " claimStatus=" + result.Status + ".");
            return (result.Kind, result.ClaimId, result.Status, result.Message);
        }
    }
}
