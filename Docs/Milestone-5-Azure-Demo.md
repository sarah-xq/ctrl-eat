# Ctrl+Eat Milestone 5 Azure demo

## Before presenting

- Open the [Azure client](https://razor-client.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io/) in a clean browser window. Have a team-approved demo account and synthetic demo data ready.
- Prepare one sample recipe with a known calorie total. If the demo environment has no recipe, create a sample ingredient and recipe during rehearsal and reuse them.
- Open the [public Razor health URL](https://razor-client.salmongrass-1f8506a7.canadacentral.azurecontainerapps.io/health). Prepare a cropped Azure resource inventory showing Container Apps, the registry and the database without subscription identifiers.

## Live run · about six minutes

| Time | Presenter | Steps and expected result |
| --- | --- | --- |
| 0:00–0:50 | Sarah | Open the app from a fresh session and sign in with the demo account. Keycloak returns the browser to the Razor client. Keep the password and account details off screen. |
| 0:50–1:45 | Sarah | Open **Recipes**, choose the sample recipe, and point out its calorie total and ingredient. The recipe details show data owned by Recipe and pulled from Ingredient. |
| 1:45–3:30 | Louis-Félix | Open **Daily meal plans → Create plan**. Choose a demo date and the sample recipe for **Breakfast**, then select **Save plan**. The plan shows the recipe and the expected calorie total. Refresh to show the saved plan is still there. |
| 3:30–4:15 | Louis-Félix | Edit the plan, clear the required **Date**, and attempt to save. The form blocks the invalid date. Cancel and confirm the previously saved plan is still visible. |
| 4:15–6:00 | Zachary | Show the Razor `/health` response, then the Azure resource inventory. Explain that Razor and Keycloak have public HTTPS ingress and the six APIs are internal. Point out the registry, PostgreSQL and the Azure Files mount for profile pictures. |

Suggested speaking cue for Louis-Félix: “The meal plan stores its own date and recipe reference. It calls the Recipe service for the calories. Refreshing shows that the saved plan still has the same recipe and total.”

## Fallback recording

Record one successful run of the same journey against the Azure URL. Start from sign-in with the credentials hidden or edit out credential entry. Include the saved plan, the required-date check, the HTTPS health response and a redacted resource inventory. Play the file through once and keep a copy on a second device. If the live demo fails, identify the part shown from the recording.

## Architecture and service ownership

Locally, `CtrlEat.AppHost` starts the Razor client, six APIs, PostgreSQL, Keycloak and two provisioners. `CtrlEat.ServiceDefaults` gives the .NET services common health, resilience and telemetry. The APIs own their data and communicate over HTTP contracts. The deployment uses these same service boundaries.

```mermaid
flowchart LR
    Browser -->|HTTPS| Razor[Razor client]
    Browser -->|OIDC over HTTPS| Keycloak[Keycloak]
    subgraph ACA[Azure Container Apps]
        Razor --> MealPlan[DailyMealPlan API]
        Razor --> Recipe[Recipe API]
        Razor --> Ingredient[Ingredient API]
        Razor --> Grocery[GroceryList API]
        Razor --> Storage[StorageLocation API]
        Razor --> User[User API]
        MealPlan --> Recipe
        MealPlan --> Ingredient
        Recipe --> Ingredient
        Grocery --> Ingredient
        Storage --> Ingredient
    end
    AppHost[Aspire AppHost] -->|composes and publishes| ACA
    Registry[Azure Container Registry] -->|container images| ACA
    ACA -->|service-owned databases| Postgres[Private PostgreSQL]
    User --> Files[Private Azure Files]
```

| API | Owns |
| --- | --- |
| Ingredient | Ingredient records and nutrition values |
| Recipe | Recipes, ingredient references and displayed recipe nutrition |
| DailyMealPlan | Dated meal plans, snack selections and saved calorie totals |
| GroceryList | Shopping lists and selected ingredient references |
| StorageLocation | Storage locations and inventory references |
| User | User profile, calorie goal and profile picture metadata |

## Deployment evidence

- [Repository and startup instructions](../README.md)
- [December 6 readiness audit](Milestone-5-Readiness-Audit.md) for the Azure inventory, the recorded deployment command and the team’s authenticated browser checks.
- [Networking and teardown instructions](Milestone-5-Phase-4A6-Azure-Networking.md). Keep resources available through the demo and follow the documented teardown after the instructor releases the environment.
- [GitHub integration PR #60](https://github.com/sarah-xq/ctrl-eat/pull/60) and [successful CI run](https://github.com/sarah-xq/ctrl-eat/actions/runs/47721735704) for the tested branch. The PR says the live Azure deployment uses the earlier December 6 revision.
- The December 7 public smoke check reached Keycloak and returned HTTP 200 with `{"status":"ok"}` from Razor `/health`. The December 6 audit records that the deployment owner signed in and reached all six API-backed areas.
