# 5. HTTP, JSON, and the claims pipeline

The companion repository is [damonshetty/aws-claims-pipeline](https://github.com/damonshetty/aws-claims-pipeline). It is a learning stack: API Gateway, Lambda, SQS, Step Functions, DynamoDB, S3. This robot is a client of that API. The request shape below was taken from that repository's README and from `src/domain/validation.ts` and `src/handlers/submit-claim.ts`.

## The call

`POST {ApiBaseUrl}/claims`

Header `Idempotency-Key`: 8 to 128 letters, numbers, dots, underscores, colons, or hyphens. This robot sends `excel-` plus the spreadsheet reference, so `ROW-001` becomes `excel-ROW-001`. A retry of the same row sends the same key and the same body. The pipeline returns the same `claimId`. The same key with a different body returns HTTP 409.

```json
{
  "claimantId": "CLM-1001",
  "claimType": "standard",
  "amount": 80.00,
  "residencyConfirmed": true,
  "flags": [],
  "evidence": {
    "fileName": "statement.pdf",
    "contentType": "application/pdf",
    "contentBase64": "JVBERi0xLjEK"
  }
}
```

`claimType` is `standard`, `complex`, or `appeal`. Flags are `vulnerable`, `safeguarding`, `appeal`, `high_value`, with no duplicates. Evidence types are `application/pdf`, `image/jpeg`, and `image/png`, at most 1 MiB. `residencyConfirmed` is a JSON boolean. Amount is a JSON number, greater than 0, at most 100000, at most two decimal places. The server sets the currency to GBP.

`ClaimRules` checks those rules before anything is typed or posted. `ClaimRules.Validate` also reads the evidence file and base64-encodes it. The log configuration in `project.json` excludes `*contentBase64*`, and the HTTP workflow logs the claim id and the status, not the body.

HTTP 202 means the claim was accepted onto the queue. It does not mean the claim was approved. The body looks like:

```json
{
  "claimId": "8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f",
  "status": "accepted",
  "idempotentReplay": false,
  "statusUrl": "/claims/8f1c3c2a-6b7e-4d1a-9c55-1a2b3c4d5e6f"
}
```

The robot then calls `GET {ApiBaseUrl}/claims/{claimId}` a couple of times (`StatusPollAttempts` in the config). A clear small claim can already be `approved`. A claim over £250, or one with a safeguarding flag, becomes `pending_review` and can sit there for days. The robot records whatever status it sees and moves on. Waiting for a person is the pipeline's job, not the robot's.

Other responses:

| HTTP | Robot's classification | Why |
| --- | --- | --- |
| 202 with a claim id | Accepted | The work is on the queue. |
| 400, 409, 422, other 4xx except 408 and 429 | Business rejection | The data or the idempotency key is wrong. Retrying the same body will fail the same way. |
| 408, 429, 5xx, network failure | System failure | Try the same key again. A 503 from this API means the row was stored and the queue send failed; the same key enqueues it. |
| GET keeps failing after a 202 | Still accepted | The claim id is kept. The message says the status read did not finish. |

`ClaimsApiClient.ClassifyStatus` is the method. `Process.xaml` turns `BusinessRejection` into `new BusinessRuleException(...)` and `SystemFailure` into `new Exception(...)`.

## Coded HttpClient, and the HTTP Request activity

The call is `Coded/SubmitClaimToApi.cs`, which uses `HttpClient`. That is deliberate. The same class is unit-tested with a fake handler, so the header, the URL, and the status split are checked on Linux. Studio also has an **HTTP Request** activity in the WebAPI package. It is the low-code version of the same call: method, endpoint, headers, body, and a status-code output. Use it when the person maintaining the process is more comfortable in the designer than in C#. The behaviour to get right is the same either way: the idempotency header, the 202, and the difference between a bad row and a down API.

## Point it at a real pipeline

1. Deploy or start the pipeline from the other repository. Its README has the LocalStack commands. Those commands were not run when that repository was prepared either.
2. In `Data/Config.xlsx` set `ApiBaseUrl` to the API base, with no `/claims` suffix. For a real API Gateway stage that is the invoke URL. For the LocalStack lab it is `http://localhost:4566/restapis/{apiId}/dev/_user_request_`.
3. Set `SubmissionMode` to `Api` or `Both`.
4. Run again. `Both` fills the form and then calls the API. The legacy reference is written to the queue before the HTTP call, so a later timeout still leaves `LEG-ROW-001` on the row.

The pipeline has no authoriser. That is called out in the other repository. Do not put real claimant data behind it, and do not put a real access key in this repository. There is nowhere to put one: the config is a base URL only.

The robot does not implement the £250 rule and it cannot reject a claim. The pipeline approves a clear case and waits for a person on the rest. Automation that records a decision is a different, and stricter, design than automation that submits a form.

## Check yourself

1. What does HTTP 202 mean for this API?
2. Why is the idempotency key derived from the spreadsheet reference?
3. What happens if the same key is sent with a different body?
4. Why is HTTP 409 a business exception and HTTP 503 a system exception?
5. Why does the robot stop polling while a claim is still `pending_review`?
6. Which fields does `ClaimRules` refuse that the form would still display?
7. What do you change in the workbook to call the pipeline, and what do you leave out of the workbook on purpose?

<details>
<summary>Answers</summary>

1. The claim was accepted onto the queue. It has not been decided.
2. So a retry sends the same key and the pipeline returns the original `claimId` instead of creating a second claim.
3. The API returns 409. The robot records a business exception and does not retry.
4. 409 means this key already belongs to a different payload, so sending it again is wrong. 503 means the claim was stored and the queue send failed, and the API's own contract says to retry the same key.
5. A person can take days. The robot's job is to capture the id and the current status, then move to the next row. The wait lives in Step Functions.
6. It checks claimant id, claim type, amount, residency, flags, and the evidence file. The display name is on the form only.
7. Set `ApiBaseUrl` to the real base and `SubmissionMode` to `Api` or `Both`. Leave out credentials. The lab API has no authoriser, and this repo has no secret store.

</details>
