# CtrlEat Milestone 5 readiness audit

December 6, 2026. The deployed demo and local Aspire flow passed their checks. Submission readiness still depends on getting the deployment fixes into the reviewed branch and confirming the courseâ€™s CI and submission requirements. The Azure audit used read-only operations.

## December 7 update

The December 6 results below describe the deployed version. The final branch adds a retry screen when an existing meal plan cannot load, account-level limits on profile writes, NuGet lock files and Dependabot configuration. A local run passed 384 tests in 17 projects after these changes. [GitHub Actions](https://github.com/sarah-xq/ctrl-eat/actions/runs/47773702432) passed the .NET and frontend builds on revision 04b6a33. These changes still need separate deployment verification before being described as live.

The final slide deck is [Milestone 5 PowerPoint](presentation/milestone-5.pptx). The [demo script](Milestone-5-Azure-Demo.md) covers the team recording and who drives each part.

The final branch retains the SkiaSharp image decoder. The separate Milestone 4 PRs document branch-specific work. Additional realm-policy and middleware changes in PR #51 were not deployed as part of this closeout.

## December 6 verified results

| Area | Result |
| --- | --- |
| Azure frontend and identity | Razor HTTPS health returned 200, plain HTTP redirected with 301, and Keycloak discovery returned 200. The prior live smoke test completed registration and sign-in and loaded all six API-backed areas. |
| Azure isolation | Razor and Keycloak have external HTTPS ingress. All six APIs have internal ingress, no additional environment HTTP routes were listed, and PostgreSQL public access was disabled in the rollout evidence. |
| Azure provisioning | `database-provisioner-k9wu5k0` and `identity-provisioner-mlj6y28` succeeded. The identity job checks the exact stored callbacks and verifies service token scopes and audiences. |
| Local Aspire | Ran a temporary copy with a fresh named PostgreSQL volume. Both provisioners finished, all six API health endpoints returned 200, Keycloak discovery returned 200, and Razor reached ready. A synthetic local sign-in loaded all six API-backed areas. Stopped the temporary AppHost and preserved volumes. |
| Tests | Prior full build had zero warnings and errors. This audit reran `dotnet test CtrlEat.slnx --nologo -warnaserror` with **377 passed, 0 failed**. Both Azure PowerShell scripts parsed without errors. |
| Profile persistence | The prior live test uploaded a PNG and saved a calorie goal, then fetched the same image bytes and goal after a fresh sign-in with a separate cookie jar. Both sessions ran on one machine. A second physical device remains a demo step. |

## Azure configuration and ingress review

- **Keycloak and PostgreSQL.** AppHost selects the optimized Azure Dockerfile, sets `KC_DB=postgres` and `KC_HEALTH_ENABLED=true`, and configures JDBC with `sslmode=verify-full&sslfactory=org.postgresql.ssl.DefaultJavaSSLFactory`. The Dockerfile sets both flags before `kc.sh build`. Live settings matched and the current image is tagged `health-fix-v1`. The Dockerfile is still untracked.
- **User API.** AppHost and Azure both use audience `ctrleat-users`, the exact Razor HTTPS origin for CORS, and the mounted profile path `/data/profile-pictures`.
- **Razor host and forwarded headers.** Azure mode validates a canonical HTTPS origin without credentials, a path, a query, a fragment, or a nondefault port. Requests must match that host and port, with a small health-path exception for probes. The application ignores forwarded headers in this mode and Azure explicitly disables ASP.NET Core automatic forwarding. The live `KnownIPNetworks=UNCONFIGURED` value is inert in this mode. Tests cover invalid origins, an unexpected host, spoofed forwarding headers, and the exact callbacks. Generic production hosting still requires a verified proxy CIDR.
- **OIDC and cookies.** The app requires HTTPS metadata, PKCE, and pushed authorization. It builds both callbacks from the configured origin. The identity provisioner replaces the redirect lists with exact values and verifies the stored values. The auth session, nonce, and correlation cookies use `SecurePolicy.Always` in Azure mode. The live login response confirmed Secure and HttpOnly on the two OIDC cookies. The earlier live sign-in exercised the callback. Logout redirect construction has an automated test, and the live logout round trip was outside this audit.
- **Hardening gaps.** The public login response had no HSTS header. With Azure terminating TLS and Razor ignoring the forwarded scheme, app-side HSTS may see the backend request as HTTP. HTTPS redirect and Secure authentication cookies were verified. Razorâ€™s antiforgery cookie has no Azure-specific Secure override in the source. Keycloak separately uses `KC_PROXY_HEADERS=xforwarded` without `KC_PROXY_TRUSTED_ADDRESSES`. Its full HTTPS hostname fixes the issuer, while proxy-header trust and origin processing still depend on the ingress boundary. ACA documents that it overwrites `X-Forwarded-Proto`, while Keycloak documents how to restrict proxy sources. Treat these as hardening items and verify actual trusted proxy addresses before configuring them. [ACA ingress](https://learn.microsoft.com/en-us/azure/container-apps/ingress-overview) Â· [Keycloak proxy configuration](https://www.keycloak.org/server/reverseproxy)

## CI and Git review

| Check | Status |
| --- | --- |
| Build and tests on .NET 10 | Verified locally. The repository has no GitHub Actions workflow or Azure Pipelines YAML to enforce it on pushes or pull requests. |
| CI deployment and evidence | The earlier 78/78 Aspire deployment is operator-reported and the Azure state is consistent with it. An external Azure DevOps pipeline, its definition, and its run history are unverified. |
| Course requirements | Milestone 5 phase notes describe implementation and deployment. The official Milestone 5 rubric and submission instructions were unavailable, so CI cadence, required PR/board evidence, and submission status remain unconfirmed. Earlier milestone PR instructions do not establish this milestoneâ€™s requirements. |
| Credentials and artifacts | The branch delta against local `origin/main` had zero matches for the scanned token, private-key, or storage-credential patterns. None of the 14 configured local secret values matched tracked added lines or untracked text. Nothing was staged. Generated Bicep, two image tarballs, and `aspire-deployment-review.zip` are untracked. Keep generated output out of the source submission. |
| Changes to review before submission | Include the currently untracked Keycloak Dockerfile and intended deployment scripts. Keep the focused Razor, AppHost, provisioner, and test changes together. Omit or narrow the temporary phase-specific Copilot instructions, reconcile the old Phase 1 external-Keycloak directions with the current README, and correct the networking parameter mismatch below. |

## Azure inventory and public URLs

Resource group `rg-ctrleat-demo`, region `canadacentral`. Container Apps environment `acaenvqcf5up2bov4l2` contains the two public apps `razor-client` and `keycloak`, six private apps `ingredient`, `recipe`, `storage-location`, `grocery-list`, `daily-meal-plan`, and `user`, plus the two manual provisioning jobs. Supporting resources are ACR `acaenvacrqcf5up2bov4l2`, PostgreSQL `postgres-qcf5up2bov4l2`, Key Vault `postgreskv-qcf5up2bov4l2`, Azure Files account `acaenvstoragevolumeqcf5u` with ACA storage `managedstoragevolumesuse`, Log Analytics `acaenvlaw-qcf5up2bov4l2`, managed identities, `vnet-ctrleat`, and its PostgreSQL private DNS zone and link.

- [Razor sign-in](https://razor-client.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io/login) and [Razor health](https://razor-client.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io/health).
- [Keycloak discovery](https://keycloak.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io/realms/ctrl-eat/.well-known/openid-configuration).
- For `ctrleat-razor-client`, the exact sign-in and post-logout callback paths on the Razor origin are `/signin-oidc` and `/signout-callback-oidc`. The allowed web origin is the Razor origin itself.

## Deployment command record

The initial operation was an Aspire deploy. The repo documents the invocation below. The exact earlier shell transcript and initial Keycloak repair commands were unavailable. Azure shows the corrected image, JDBC options, and the User revision with the manual audience and CORS fixes.

```powershell
aspire deploy --apphost src/CtrlEat.AppHost/CtrlEat.AppHost.csproj --environment Production
```

The successful targeted recovery used the following sequence. The commands are historical and were not rerun during this audit.

```powershell
$g = 'rg-ctrleat-demo'
$acr = 'acaenvacrqcf5up2bov4l2'
$tag = 'demo-20261206-recovery1'
$origin = 'https://razor-client.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io'

dotnet publish src/CtrlEat.RazorClient/CtrlEat.RazorClient.csproj -c Release --os linux --arch x64 /t:PublishContainer -p:ContainerRepository=razor-client "-p:ContainerImageTag=$tag" "-p:ContainerArchiveOutputPath=../../artifacts/razor-client-$tag.tar"
dotnet publish src/CtrlEat.IdentityProvisioner/CtrlEat.IdentityProvisioner.csproj -c Release --os linux --arch x64 /t:PublishContainer -p:ContainerRepository=identity-provisioner "-p:ContainerImageTag=$tag" "-p:ContainerArchiveOutputPath=../../artifacts/identity-provisioner-$tag.tar"
az acr login --name $acr
foreach ($name in @('identity-provisioner', 'razor-client')) {
    docker load -i "artifacts/$name-$tag.tar"
    docker tag "${name}:$tag" "${acr}.azurecr.io/${name}:$tag"
    docker push "${acr}.azurecr.io/${name}:$tag"
}

az containerapp update -g $g -n razor-client --image "${acr}.azurecr.io/razor-client:$tag" --revision-suffix demo-recovery1 --set-env-vars AzureIngress__Enabled=true "AzureIngress__PublicOrigin=$origin" Authentication__RequireHttpsMetadata=true ASPNETCORE_FORWARDEDHEADERS_ENABLED=false --query properties.latestRevisionName -o tsv
az containerapp job update -g $g -n identity-provisioner --image "${acr}.azurecr.io/identity-provisioner:$tag" --set-env-vars "IdentityProvisioning__RazorPublicBaseUrl=$origin" --query 'properties.template.containers[].image' -o tsv
# Confirm the new Razor revision is healthy while ingress is still private.
az containerapp revision list -g $g -n razor-client -o table
az containerapp job start -g $g -n identity-provisioner --query name -o tsv
# Confirm this execution succeeded before changing ingress.
az containerapp job execution list -g $g -n identity-provisioner -o table
az containerapp ingress enable -g $g -n razor-client --type external --target-port 8080 --transport auto --allow-insecure false
```

The existing database job had already succeeded. The recovery preserved Azure Files, existing secret references, and all six private API endpoints.

## Inputs for a future approved deployment

- Use the expected Azure CLI tenant/subscription, `Azure__SubscriptionId`, `Azure__ResourceGroup=rg-ctrleat-demo`, and `Azure__Location=canadacentral`. Select Aspire environment `Production`. [Aspire Azure settings](https://aspire.dev/deployment/azure/)
- Export the full ARM IDs as `CTRLEAT_ACA_SUBNET_ID` for `vnet-ctrleat/snet-containerapps`, `CTRLEAT_POSTGRES_SUBNET_ID` for `vnet-ctrleat/snet-postgres`, and `CTRLEAT_POSTGRES_DNS_ID` for `ctrleat.private.postgres.database.azure.com`. AppHost currently reads these environment variables directly. The similarly named `Parameters:*` entries in the networking instructions do not supply the values used by those infrastructure callbacks.
- Under `Parameters:`, set `razor-public-ingress-enabled=true`, `razor-azure-https-ingress-enabled=true`, and `razor-public-origin` to the exact Razor HTTPS origin. Set `postgres-admin-username` if it differs from `ctrleatadmin`. Set `aca-forwarded-headers-trusted-networks` only for the alternate trusted-proxy path and only to verified CIDRs.
- Supply the five confidential client secrets `razor-client-secret`, `recipe-ingredient-client-secret`, `storage-location-ingredient-client-secret`, `grocery-list-ingredient-client-secret`, and `daily-meal-plan-dependency-client-secret`. Supply `keycloak-admin-password`, `postgres-admin-password`, and the passwords with suffix `-db-password` for `ingredients`, `recipes`, `storage-locations`, `grocery-lists`, `daily-meal-plans`, `users`, and `keycloak`. Provide values through local user secrets or the deployment secret store.
- For a new environment, provision the database before Keycloak starts. Verify Keycloak discovery and the resolved Razor origin before starting identity provisioning. Confirm exact callbacks, then expose Razor with HTTPS-only ingress. A clean deployment from the reviewed branch has yet to be verified.

## Three-minute demonstration

1. **Authentication.** Open the public Razor URL in a fresh browser session. Sign in using a demo account. Show the redirect to Keycloak and the return to CtrlEat over HTTPS. Keep credentials off screen.
2. **Service-to-service communication.** Open Ingredients and select or create a recognizable demo ingredient. In Recipes, create a recipe that includes it and reopen the saved recipe. Explain that the browser calls Razor, Razor calls the private Recipe API, and Recipe validates the ingredient through the private Ingredient API using its scoped service token. Show the retrieved ingredient name on the recipe.
3. **Picture persistence.** In Users, upload a small PNG and show the preview. On a second physical device, open the same public URL, sign in as the same user, and show the existing picture without uploading again. Sign out and show the return to the sign-in flow if time permits.
