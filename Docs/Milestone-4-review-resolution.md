# Milestone 4 review resolution register

Source: `FEEDBACK_ctrl-eat.pdf` (2026-12-01), score 76/100. This register maps
every open review issue and every "Fix first" finding to the branch that
resolves it and the automated evidence that proves the behaviour. It does not
replace peer review or the milestone pull request.

## Open issues

| Issue | Finding | Branch | Resolving commit | Automated evidence |
| --- | --- | --- | --- | --- |
| #38 | A same-format replacement overwrote the object the saved profile still referenced; failed-save cleanup then deleted it | `fix/issue-38-preserve-profile-picture` | `Store each profile picture under a unique object name` | Unit: `ProfilePictureStorageTests.ReplacingSameFormatKeepsPreviousObjectReadable`, `UnsafeStorageKeysAreRejected`. API: `FailedReplacementPreservesPreviousPictureAndMetadata` |
| #39 | Signature checks accepted header-only and truncated files | `fix/issue-39-parse-image-structure` | `Walk image container structure instead of trusting signatures` | Unit: `CompleteJpegPngAndWebPImagesProduceDocumentedFormats`, `HeadersWithoutImageDataAreRejected`, `TruncatedAndTrailingDataAreRejected`, `CorruptedPngChunkDataIsRejected`, `ContentMustMatchItsDeclaredFormat` |
| #40 | The multipart request cap equalled the encoded file limit, so a 5 MiB file was rejected by framing overhead | `fix/issue-40-multipart-size-limit` | `Allow multipart envelope overhead above the 5 MiB file limit` | API: `FiveMebibyteUploadIsAcceptedAndOneByteOverIsRejected` (accepts exactly 5 MiB, rejects 5 MiB + 1 byte, keeps the saved image) |
| #41 | Negative credential and scope checks did not cover the picture routes | `fix/issue-41-picture-authz-tests` | `Test authentication and scope enforcement on the picture routes` | API: `PictureRoutesRequireAuthenticationAndScopes` (401 without/expired credentials, 403 for each missing scope on both routes, success with the designated scope) |
| #42 | The cross-device test uploaded identical bytes for both accounts | `fix/issue-42-distinct-picture-isolation` | `Verify picture write isolation with distinct images` | API: `CrossDeviceWorkflowUsesIndependentSessionsAndSharedPicture` (distinct JPEG/PNG per account, both read back after both writes) |
| #43 | Validator guidance did not require image evidence | `fix/issue-43-validator-guidance` | `Require image evidence in the validator guidance` | `.github/agents/ctrl-eat-validator.agent.md`, `.github/skills/ctrl-eat-validate/SKILL.md`, threat-model verification matrix |

## Review findings without a prior issue

| Finding | Area | Branch | Resolving commit | Automated evidence |
| --- | --- | --- | --- | --- |
| No algorithm pin on token validation | Authentication (B) | `fix/feedback-algorithm-pin` | `Pin the accepted JWT signing algorithm` | API: `PublicHealthAndInvalidBearerRequests` rejects RS512 and PS256 tokens with 401 |
| No HSTS, HTTPS redirection or security headers | Configuration (A02) | `fix/feedback-security-headers` | `Send HSTS, HTTPS redirection and baseline security headers` | API: `ResponsesCarrySecurityHeadersAndHstsOutsideDevelopment`, `DevelopmentResponsesCarryHeadersWithoutHsts` |
| No rate limiting on upload or goal writes | Design (A06) | `fix/feedback-write-rate-limit` | `Rate-limit profile and picture writes per account` | API: `WriteRoutesAreRateLimitedPerAccount` (fourth write and a picture upload return 429, second account unaffected) |
| No global exception handler, no ProblemDetails, no authentication-failure logging | Logging/exceptional conditions (A09, A10) | `fix/feedback-exception-handling` | `Return ProblemDetails for unhandled failures and log auth failures` | API: `UnhandledFailuresReturnProblemDetailsWithoutInternalDetail`, `AuthenticationFailuresAreLoggedWithoutTokenContent` |
| No `Cache-Control`/`nosniff` on the private picture response; storage failures returned 502 while the contract said 503 | Profile picture (F) | `fix/feedback-private-image-headers` | `Mark private image responses non-cacheable and align failure status` | API: `PrivatePictureResponseIsNotCacheable`, `StorageFailureReturnsSafeServiceUnavailableWithoutSecretDetails` |
| Realm had no lockout, password policy or MFA | Authentication (A07) | `fix/feedback-realm-hardening` | `Harden the development realm with lockout, password policy and MFA` | `dev/user-identity/ctrl-eat-realm.json` (brute-force lockout, password policy, TOTP policy, `CONFIGURE_TOTP` default action). Not import-tested here: no identity provider runs in the build environment |
| No `packages.lock.json`, no Dependabot, no CI | Supply chain (A03) | `chore/feedback-supply-chain` | `Lock NuGet dependencies and add CI plus Dependabot` | `dotnet restore --locked-mode` succeeds with the committed lock files; `.github/workflows/build.yml`, `.github/dependabot.yml` |

## Execution evidence

Environment: .NET SDK 10.0.404 on Linux, Node 24 available for the client build.

```text
dotnet build CtrlEat.slnx              -> 0 errors (73 pre-existing warnings)
dotnet test  CtrlEat.slnx              -> 43 passed, 0 failed
  CtrlEat.Tests                        11 passed
  User.UnitTests                       15 passed
  User.IntegrationTests                17 passed
dotnet restore CtrlEat.slnx --locked-mode -> succeeded
```

The earlier submission note that test-host execution was blocked is resolved:
the .NET 10 SDK is installed and both test projects execute their tests.

## Outstanding

- Peer review by a team member for each branch; an agent cannot approve.
- The milestone pull request from `feature/milestone-4-security` into `main`.
- Keycloak realm import check for the hardened development realm.
- A browser end-to-end test and a CI run; neither is available in this
  workspace.
