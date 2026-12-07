using Azure.Provisioning.AppContainers;
using Azure.Provisioning.PostgreSql;
using Aspire.Hosting.Azure;
using Azure.Core;
using Azure.Provisioning;
using Azure.Provisioning.KeyVault;

var builder = DistributedApplication.CreateBuilder(args);
var isLocalRun = builder.ExecutionContext.IsRunMode;

var razorSecret = builder.AddParameter("razor-client-secret", secret: true);
var recipeIngredientSecret = builder.AddParameter("recipe-ingredient-client-secret", secret: true);
var storageLocationIngredientSecret = builder.AddParameter("storage-location-ingredient-client-secret", secret: true);
var groceryListIngredientSecret = builder.AddParameter("grocery-list-ingredient-client-secret", secret: true);
var dailyMealPlanDependencySecret = builder.AddParameter("daily-meal-plan-dependency-client-secret", secret: true);
var keycloakAdminPassword = builder.AddParameter("keycloak-admin-password", secret: true);
var localPostgresPasswordConfigured = isLocalRun
    && !string.IsNullOrWhiteSpace(builder.Configuration["Parameters:local-postgres-admin-password"]);
var postgresAdminPassword = builder.AddParameter(
    localPostgresPasswordConfigured ? "local-postgres-admin-password" : "postgres-admin-password", secret: true);
var postgresAdminUsername = builder.AddParameter(
    isLocalRun ? "local-postgres-admin-username" : "postgres-admin-username",
    isLocalRun ? "postgres" : "ctrleatadmin");
var ingredientsDatabasePassword = builder.AddParameter("ingredients-db-password", secret: true);
var recipesDatabasePassword = builder.AddParameter("recipes-db-password", secret: true);
var storageLocationsDatabasePassword = builder.AddParameter("storage-locations-db-password", secret: true);
var groceryListsDatabasePassword = builder.AddParameter("grocery-lists-db-password", secret: true);
var dailyMealPlansDatabasePassword = builder.AddParameter("daily-meal-plans-db-password", secret: true);
var usersDatabasePassword = builder.AddParameter("users-db-password", secret: true);
var keycloakDatabasePassword = builder.AddParameter("keycloak-db-password", secret: true);
var acaInfrastructureSubnetId = builder.AddParameter("aca-infrastructure-subnet-resource-id", "UNCONFIGURED");
var acaForwardedHeadersTrustedNetworks = builder.AddParameter("aca-forwarded-headers-trusted-networks", "UNCONFIGURED");
var razorPublicIngress = builder.AddParameter("razor-public-ingress-enabled", "false");
var razorAzureHttpsIngress = builder.AddParameter("razor-azure-https-ingress-enabled", "false");
var razorPublicOrigin = builder.AddParameter("razor-public-origin", "UNCONFIGURED");
var postgresDelegatedSubnetId = builder.AddParameter("postgres-delegated-subnet-resource-id", "UNCONFIGURED");
var postgresPrivateDnsZoneId = builder.AddParameter("postgres-private-dns-zone-resource-id", "UNCONFIGURED");
var hasTrustedIngressNetworks = HasValidTrustedIngressNetworks(
    builder.Configuration["Parameters:aca-forwarded-headers-trusted-networks"]);
var razorPublicIngressValue = builder.Configuration["Parameters:razor-public-ingress-enabled"] ?? "false";
if (!bool.TryParse(razorPublicIngressValue, out var enableRazorPublicIngress))
{
    throw new InvalidOperationException("Parameters:razor-public-ingress-enabled must be true or false.");
}
var razorAzureHttpsIngressValue = builder.Configuration["Parameters:razor-azure-https-ingress-enabled"] ?? "false";
if (!bool.TryParse(razorAzureHttpsIngressValue, out var enableRazorAzureHttpsIngress))
{
    throw new InvalidOperationException("Parameters:razor-azure-https-ingress-enabled must be true or false.");
}
var configuredRazorPublicOrigin = builder.Configuration["Parameters:razor-public-origin"];
if (builder.ExecutionContext.IsPublishMode && enableRazorAzureHttpsIngress && !enableRazorPublicIngress)
{
    throw new InvalidOperationException(
        "Azure HTTPS ingress mode requires Parameters:razor-public-ingress-enabled=true.");
}
if (builder.ExecutionContext.IsPublishMode && enableRazorAzureHttpsIngress)
{
    configuredRazorPublicOrigin = ValidatePublicHttpsOrigin(configuredRazorPublicOrigin);
}
if (builder.ExecutionContext.IsPublishMode && enableRazorPublicIngress
    && !enableRazorAzureHttpsIngress && !hasTrustedIngressNetworks)
{
    throw new InvalidOperationException(
        "Razor public ingress requires verified, non-default ACA ingress proxy CIDRs in Parameters:aca-forwarded-headers-trusted-networks.");
}

var acaEnvironment = builder.AddAzureContainerAppEnvironment("aca-env")
    .ConfigureInfrastructure(infrastructure =>
    {
        if (!builder.ExecutionContext.IsPublishMode)
        {
            return;
        }

        var managedEnvironment = infrastructure.GetProvisionableResources()
            .OfType<ContainerAppManagedEnvironment>()
            .Single();
        managedEnvironment.VnetConfiguration = new ContainerAppVnetConfiguration
        {
            InfrastructureSubnetId = new BicepValue<ResourceIdentifier>(GetRequiredResourceIdentifier(
    Environment.GetEnvironmentVariable("CTRLEAT_ACA_SUBNET_ID"),
    "CTRLEAT_ACA_SUBNET_ID")),
            IsInternal = false
        };
    });

var postgresKeyVault = builder.AddAzureKeyVault("postgres-kv");
var postgres = builder.AddAzurePostgresFlexibleServer("postgres")
    .WithPasswordAuthentication(postgresKeyVault, postgresAdminUsername, postgresAdminPassword)
    .RunAsContainer(container => container.WithDataVolume("ctrleat-postgres-data"))
    .ConfigureInfrastructure(infrastructure =>
    {
        if (!builder.ExecutionContext.IsPublishMode)
        {
            return;
        }

        foreach (var firewallRule in infrastructure.GetProvisionableResources()
                     .OfType<PostgreSqlFlexibleServerFirewallRule>()
                     .ToArray())
        {
            infrastructure.Remove(firewallRule);
        }

        var server = infrastructure.GetProvisionableResources()
            .OfType<PostgreSqlFlexibleServer>()
            .Single();
        server.Sku = new PostgreSqlFlexibleServerSku
        {
            Name = "Standard_B1ms",
            Tier = PostgreSqlFlexibleServerSkuTier.Burstable
        };
        server.Storage = new PostgreSqlFlexibleServerStorage { StorageSizeInGB = 32 };
        server.AuthConfig = new PostgreSqlFlexibleServerAuthConfig
        {
            ActiveDirectoryAuth = PostgreSqlFlexibleServerActiveDirectoryAuthEnum.Disabled,
            PasswordAuth = PostgreSqlFlexibleServerPasswordAuthEnum.Enabled
        };
        server.Network = new PostgreSqlFlexibleServerNetwork
        {
            PublicNetworkAccess = PostgreSqlFlexibleServerPublicNetworkAccessState.Disabled,
            DelegatedSubnetResourceId = new BicepValue<ResourceIdentifier>(GetRequiredResourceIdentifier(
    Environment.GetEnvironmentVariable("CTRLEAT_POSTGRES_SUBNET_ID"),
    "CTRLEAT_POSTGRES_SUBNET_ID")),
            PrivateDnsZoneArmResourceId = new BicepValue<ResourceIdentifier>(GetRequiredResourceIdentifier(
    Environment.GetEnvironmentVariable("CTRLEAT_POSTGRES_DNS_ID"),
    "CTRLEAT_POSTGRES_DNS_ID"))
        };
    });
var ingredientsDb = postgres.AddDatabase("ingredients-db", "ingredients");
var recipesDb = postgres.AddDatabase("recipes-db", "recipes");
var storageLocationsDb = postgres.AddDatabase("storage-locations-db", "storage_locations");
var groceryListsDb = postgres.AddDatabase("grocery-lists-db", "grocery_lists");
var dailyMealPlansDb = postgres.AddDatabase("daily-meal-plans-db", "daily_meal_plans");
var usersDb = postgres.AddDatabase("users-db", "users");
var keycloakDb = postgres.AddDatabase("keycloak-db", "keycloak");

var databaseProvisioner = builder.AddDotnetProject("database-provisioner", "../CtrlEat.DatabaseProvisioner/CtrlEat.DatabaseProvisioner.csproj")
    .WaitFor(ingredientsDb)
    .WaitFor(recipesDb)
    .WaitFor(storageLocationsDb)
    .WaitFor(groceryListsDb)
    .WaitFor(dailyMealPlansDb)
    .WaitFor(usersDb)
    .WaitFor(keycloakDb)
    .WithEnvironment("ConnectionStrings__postgres", AdministratorConnectionString(postgres, postgresAdminUsername, postgresAdminPassword))
    .WithEnvironment("DatabaseProvisioning__IngredientsPassword", ingredientsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__RecipesPassword", recipesDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__StorageLocationsPassword", storageLocationsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__GroceryListsPassword", groceryListsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__DailyMealPlansPassword", dailyMealPlansDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__UsersPassword", usersDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__KeycloakPassword", keycloakDatabasePassword);

var keycloak = isLocalRun
    ? builder.AddContainer("keycloak", "quay.io/keycloak/keycloak", "26.8.1")
        .WithArgs("start-dev", "--import-realm")
    : builder.AddDockerfile("keycloak", "../../dev/user-identity")
        .WithArgs("start", "--optimized", "--import-realm");

keycloak
    .WithEnvironment("KC_DB", "postgres")
    .WithEnvironment("KC_DB_USERNAME", "keycloak_app")
    .WithEnvironment("KC_DB_PASSWORD", keycloakDatabasePassword)
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_USERNAME", "admin")
    .WithEnvironment("KC_BOOTSTRAP_ADMIN_PASSWORD", keycloakAdminPassword)
    .WithEnvironment("KC_HOSTNAME_STRICT", "true")
    .WithEnvironment("KC_HEALTH_ENABLED", "true")
    .WaitForCompletion(databaseProvisioner);

if (isLocalRun)
{
    keycloak
        .WithEnvironment("KC_HOSTNAME", "http://localhost:8083")
        .WithEnvironment("KC_DB_URL_HOST", "postgres")
        .WithEnvironment("KC_DB_URL_PORT", "5432")
        .WithEnvironment("KC_DB_URL_DATABASE", "keycloak")
        .WithBindMount(Path.Combine(AppContext.BaseDirectory, "ctrl-eat-realm.json"), "/opt/keycloak/data/import/ctrl-eat-realm.json", isReadOnly: true)
        .WithHttpEndpoint(port: 8083, targetPort: 8080, name: "http");
}
else
{
    keycloak
        .WithEnvironment("KC_HTTP_ENABLED", "true")
        .WithEnvironment("KC_PROXY_HEADERS", "xforwarded")
        .WithEnvironment("KC_DB_URL", ReferenceExpression.Create(
    $"jdbc:postgresql://{postgres.Resource.Host}:{postgres.Resource.Port}/keycloak?sslmode=verify-full&sslfactory=org.postgresql.ssl.DefaultJavaSSLFactory"))
        .WithHttpEndpoint(targetPort: 8080, name: "http");
}

keycloak
    .WithExternalHttpEndpoints()
    .WithEnvironment("KC_HTTP_MANAGEMENT_PORT", "9000")
    .WithHttpEndpoint(port: 9000, targetPort: 9000, name: "management")
    .WithEndpoint("management", endpoint => endpoint.IsExternal = false)
    .WithHttpHealthCheck("/health/ready", endpointName: "management");
keycloak.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());

var keycloakBaseUrl = isLocalRun
    ? ReferenceExpression.Create($"http://localhost:8083")
    : CreatePublicEndpointBaseUrl(keycloak.GetEndpoint("http"));
if (!isLocalRun)
{
    keycloak.WithEnvironment("KC_HOSTNAME", keycloakBaseUrl);
}

var authority = ReferenceExpression.Create($"{keycloakBaseUrl}/realms/ctrl-eat");
var tokenEndpoint = ReferenceExpression.Create($"{authority}/protocol/openid-connect/token");

var razorClient = builder.AddDotnetProject("razor-client", "../CtrlEat.RazorClient/CtrlEat.RazorClient.csproj");
if (!builder.ExecutionContext.IsPublishMode || enableRazorPublicIngress)
{
    razorClient.WithExternalHttpEndpoints();
}
else
{
    // Keep Razor private unless public ingress is explicitly enabled.
    razorClient.WithEndpoint("http", endpoint => endpoint.IsExternal = false);
}
var razorPublicBaseUrl = isLocalRun
    ? ReferenceExpression.Create($"http://localhost")
    : enableRazorAzureHttpsIngress
        ? ReferenceExpression.Create($"{configuredRazorPublicOrigin!}")
        : CreatePublicEndpointBaseUrl(razorClient.GetEndpoint("http"));

if (builder.ExecutionContext.IsPublishMode && enableRazorAzureHttpsIngress)
{
    razorClient.PublishAsAzureContainerApp((_, app) =>
        app.Configuration.Ingress.AllowInsecure = false);
}

var identityProvisioner = builder.AddDotnetProject("identity-provisioner", "../CtrlEat.IdentityProvisioner/CtrlEat.IdentityProvisioner.csproj")
    .WaitFor(keycloak)
    .WithEnvironment("IdentityProvisioning__BaseUrl", keycloakBaseUrl)
    .WithEnvironment("IdentityProvisioning__AdminUsername", "admin")
    .WithEnvironment("IdentityProvisioning__AdminPassword", keycloakAdminPassword)
    .WithEnvironment("IdentityProvisioning__RazorClientSecret", razorSecret)
    .WithEnvironment("IdentityProvisioning__RecipeClientSecret", recipeIngredientSecret)
    .WithEnvironment("IdentityProvisioning__StorageLocationClientSecret", storageLocationIngredientSecret)
    .WithEnvironment("IdentityProvisioning__GroceryListClientSecret", groceryListIngredientSecret)
    .WithEnvironment("IdentityProvisioning__DailyMealPlanClientSecret", dailyMealPlanDependencySecret);

if (builder.ExecutionContext.IsPublishMode && enableRazorPublicIngress)
{
    identityProvisioner.WithEnvironment("IdentityProvisioning__RazorPublicBaseUrl", razorPublicBaseUrl);
}

if (builder.ExecutionContext.IsPublishMode)
{
    databaseProvisioner.PublishAsAzureContainerAppJob();
    identityProvisioner.PublishAsAzureContainerAppJob();
}

var profilePicturePath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "CtrlEat",
    "profile-pictures");

var ingredient = builder.AddDotnetProject("ingredient", "../Ingredient.Api/Ingredient.Api.csproj")
    .WaitFor(ingredientsDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__Ingredient", ServiceConnectionString(postgres, "ingredients", "ingredients_app", ingredientsDatabasePassword))
    .WithHttpHealthCheck("/health");
ingredient.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());
var ingredientApiBaseUrl = builder.ExecutionContext.IsPublishMode
    ? CreateInternalEndpointBaseUrl(ingredient.GetEndpoint("http"))
    : ReferenceExpression.Create($"https+http://{ingredient.Resource.Name}");

var recipe = builder.AddDotnetProject("recipe", "../Recipe.Api/Recipe.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(recipesDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__Recipe", ServiceConnectionString(postgres, "recipes", "recipes_app", recipesDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", ingredientApiBaseUrl)
    .WithEnvironment("IngredientApi__TokenEndpoint", tokenEndpoint)
    .WithEnvironment("IngredientApi__ClientId", "ctrleat-recipes-service")
    .WithEnvironment("IngredientApi__ClientSecret", recipeIngredientSecret)
    .WithHttpHealthCheck("/health");
recipe.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());
var recipeApiBaseUrl = builder.ExecutionContext.IsPublishMode
    ? CreateInternalEndpointBaseUrl(recipe.GetEndpoint("http"))
    : ReferenceExpression.Create($"https+http://{recipe.Resource.Name}");

var storageLocation = builder.AddDotnetProject("storage-location", "../StorageLocation.Api/StorageLocation.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(storageLocationsDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__StorageLocation", ServiceConnectionString(postgres, "storage_locations", "storage_locations_app", storageLocationsDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", ingredientApiBaseUrl)
    .WithEnvironment("IngredientApi__TokenEndpoint", tokenEndpoint)
    .WithEnvironment("IngredientApi__ClientSecret", storageLocationIngredientSecret)
    .WithHttpHealthCheck("/health");
storageLocation.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());

var groceryList = builder.AddDotnetProject("grocery-list", "../GroceryList.Api/GroceryList.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(groceryListsDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__GroceryList", ServiceConnectionString(postgres, "grocery_lists", "grocery_lists_app", groceryListsDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", ingredientApiBaseUrl)
    .WithEnvironment("IngredientApi__TokenEndpoint", tokenEndpoint)
    .WithEnvironment("IngredientApi__ClientSecret", groceryListIngredientSecret)
    .WithHttpHealthCheck("/health");
groceryList.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());

var dailyMealPlan = builder.AddDotnetProject("daily-meal-plan", "../DailyMealPlan.Api/DailyMealPlan.Api.csproj")
    .WithReference(ingredient)
    .WithReference(recipe)
    .WaitFor(ingredient)
    .WaitFor(recipe)
    .WaitFor(dailyMealPlansDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__DailyMealPlan", ServiceConnectionString(postgres, "daily_meal_plans", "daily_meal_plans_app", dailyMealPlansDatabasePassword))
    .WithEnvironment("LookupServices__IngredientBaseUrl", ingredientApiBaseUrl)
    .WithEnvironment("LookupServices__RecipeBaseUrl", recipeApiBaseUrl)
    .WithEnvironment("DependencyAuthentication__TokenEndpoint", tokenEndpoint)
    .WithEnvironment("DependencyAuthentication__ClientSecret", dailyMealPlanDependencySecret)
    .WithHttpHealthCheck("/health");
dailyMealPlan.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());

var user = builder.AddDotnetProject("user", "../User.Api/User.Api.csproj")
    .WaitFor(usersDb)
    .WaitForCompletion(databaseProvisioner)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Authentication__Audience", "ctrleat-users")
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__User", ServiceConnectionString(postgres, "users", "users_app", usersDatabasePassword))
    .WithHttpHealthCheck("/health");

if (builder.ExecutionContext.IsPublishMode)
{
    user.WithEnvironment("Cors__ClientOrigin", razorPublicBaseUrl);
}
user.WithRoleAssignments(postgresKeyVault, Array.Empty<KeyVaultBuiltInRole>());

if (builder.ExecutionContext.IsPublishMode)
{
    user.WithVolume(
        "user-profile-pictures",
        "/data/profile-pictures",
        env: "ProfilePictures__StoragePath",
        isReadOnly: false);
}
else
{
    user.WithEnvironment("ProfilePictures__StoragePath", profilePicturePath);
}

razorClient
    .WithReference(ingredient)
    .WithReference(recipe)
    .WithReference(storageLocation)
    .WithReference(groceryList)
    .WithReference(dailyMealPlan)
    .WithReference(user)
    .WaitFor(ingredient)
    .WaitFor(recipe)
    .WaitFor(storageLocation)
    .WaitFor(groceryList)
    .WaitFor(dailyMealPlan)
    .WaitFor(user)
    .WaitForCompletion(identityProvisioner)
    .WithEnvironment("IngredientApi__BaseUrl", ingredientApiBaseUrl)
    .WithEnvironment("RecipeApi__BaseUrl", recipeApiBaseUrl)
    .WithEnvironment("StorageLocationApi__BaseUrl", builder.ExecutionContext.IsPublishMode
        ? CreateInternalEndpointBaseUrl(storageLocation.GetEndpoint("http"))
        : ReferenceExpression.Create($"https+http://{storageLocation.Resource.Name}"))
    .WithEnvironment("GroceryListApi__BaseUrl", builder.ExecutionContext.IsPublishMode
        ? CreateInternalEndpointBaseUrl(groceryList.GetEndpoint("http"))
        : ReferenceExpression.Create($"https+http://{groceryList.Resource.Name}"))
    .WithEnvironment("DailyMealPlanApi__BaseUrl", builder.ExecutionContext.IsPublishMode
        ? CreateInternalEndpointBaseUrl(dailyMealPlan.GetEndpoint("http"))
        : ReferenceExpression.Create($"https+http://{dailyMealPlan.Resource.Name}"))
    .WithEnvironment("UserApi__BaseUrl", builder.ExecutionContext.IsPublishMode
        ? CreateInternalEndpointBaseUrl(user.GetEndpoint("http"))
        : ReferenceExpression.Create($"https+http://{user.Resource.Name}"))
    .WithEnvironment("Authentication__Authority", authority)
    .WithEnvironment("Authentication__ClientId", "ctrleat-razor-client")
    .WithEnvironment("Authentication__ClientSecret", razorSecret)
    .WithHttpHealthCheck("/health");

if (builder.ExecutionContext.IsPublishMode && enableRazorAzureHttpsIngress)
{
    razorClient
        .WithEnvironment("AzureIngress__Enabled", "true")
        .WithEnvironment("AzureIngress__PublicOrigin", configuredRazorPublicOrigin!)
        .WithEnvironment("Authentication__RequireHttpsMetadata", "true")
        .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "false");
}
else if (!isLocalRun)
{
    razorClient.WithEnvironment("ForwardedHeaders__KnownIPNetworks", acaForwardedHeadersTrustedNetworks);
}

builder.Build().Run();

static ResourceIdentifier GetRequiredResourceIdentifier(string? resourceId, string parameterKey)
{
    if (string.IsNullOrWhiteSpace(resourceId) || resourceId == "UNCONFIGURED")
    {
        throw new InvalidOperationException($"{parameterKey} must be configured with an Azure resource ID when publishing.");
    }

    return new ResourceIdentifier(resourceId);
}

static string ValidatePublicHttpsOrigin(string? value)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var origin)
        || origin.Scheme != Uri.UriSchemeHttps
        || !origin.IsDefaultPort
        || !string.IsNullOrEmpty(origin.UserInfo)
        || origin.AbsolutePath != "/"
        || !string.IsNullOrEmpty(origin.Query)
        || !string.IsNullOrEmpty(origin.Fragment)
        || origin.IsLoopback
        || origin.Host.Contains('*')
        || Uri.CheckHostName(origin.Host) == UriHostNameType.Unknown)
    {
        throw new InvalidOperationException(
            "Parameters:razor-public-origin must be a public HTTPS origin without a path, query, fragment, credentials, or non-default port when Azure HTTPS ingress is enabled.");
    }

    return origin.GetLeftPart(UriPartial.Authority);
}

static ReferenceExpression AdministratorConnectionString(
    IResourceBuilder<AzurePostgresFlexibleServerResource> postgres,
    IResourceBuilder<ParameterResource> username,
    IResourceBuilder<ParameterResource> password)
{
    var sslMode = postgres.Resource.IsContainer ? string.Empty : ";Ssl Mode=VerifyFull";
    return ReferenceExpression.Create(
        $"Host={postgres.Resource.Host};Port={postgres.Resource.Port};Database=postgres;Username={username};Password={password}{sslMode}");
}

static ReferenceExpression CreatePublicEndpointBaseUrl(EndpointReference endpoint) =>
    ReferenceExpression.Create($"https://{endpoint.Property(EndpointProperty.Host)}");

static ReferenceExpression CreateInternalEndpointBaseUrl(EndpointReference endpoint) =>
    // The target API endpoint remains internal (not marked external); ACA terminates TLS at ingress.
    ReferenceExpression.Create($"https://{endpoint.Property(EndpointProperty.Host)}");

static bool HasValidTrustedIngressNetworks(string? configuredNetworks)
{
    var networks = (configuredNetworks ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    return networks.Length > 0
        && networks.All(network =>
            System.Net.IPNetwork.TryParse(network, out var parsedNetwork)
            && parsedNetwork.PrefixLength > 0);
}

static ReferenceExpression ServiceConnectionString(
    IResourceBuilder<AzurePostgresFlexibleServerResource> postgres,
    string database,
    string user,
    IResourceBuilder<ParameterResource> password)
{
    var sslMode = postgres.Resource.IsContainer ? string.Empty : ";Ssl Mode=VerifyFull";
    return ReferenceExpression.Create(
        $"Host={postgres.Resource.Host};Port={postgres.Resource.Port};Database={database};Username={user};Password={password}{sslMode}");
}
