var builder = DistributedApplication.CreateBuilder(args);

var razorSecret = builder.AddParameter("razor-client-secret", secret: true);
var recipeIngredientSecret = builder.AddParameter("recipe-ingredient-client-secret", secret: true);
var storageLocationIngredientSecret = builder.AddParameter("storage-location-ingredient-client-secret", secret: true);
var groceryListIngredientSecret = builder.AddParameter("grocery-list-ingredient-client-secret", secret: true);
var dailyMealPlanDependencySecret = builder.AddParameter("daily-meal-plan-dependency-client-secret", secret: true);
var postgresAdminPassword = builder.AddParameter("postgres-admin-password", secret: true);
var ingredientsDatabasePassword = builder.AddParameter("ingredients-db-password", secret: true);
var recipesDatabasePassword = builder.AddParameter("recipes-db-password", secret: true);
var storageLocationsDatabasePassword = builder.AddParameter("storage-locations-db-password", secret: true);
var groceryListsDatabasePassword = builder.AddParameter("grocery-lists-db-password", secret: true);
var dailyMealPlansDatabasePassword = builder.AddParameter("daily-meal-plans-db-password", secret: true);
var usersDatabasePassword = builder.AddParameter("users-db-password", secret: true);

var postgres = builder.AddPostgres("postgres", password: postgresAdminPassword)
    .WithDataVolume("ctrleat-postgres-data");
var ingredientsDb = postgres.AddDatabase("ingredients-db", "ingredients");
var recipesDb = postgres.AddDatabase("recipes-db", "recipes");
var storageLocationsDb = postgres.AddDatabase("storage-locations-db", "storage_locations");
var groceryListsDb = postgres.AddDatabase("grocery-lists-db", "grocery_lists");
var dailyMealPlansDb = postgres.AddDatabase("daily-meal-plans-db", "daily_meal_plans");
var usersDb = postgres.AddDatabase("users-db", "users");

var databaseProvisioner = builder.AddDotnetProject("database-provisioner", "../CtrlEat.DatabaseProvisioner/CtrlEat.DatabaseProvisioner.csproj")
    .WithReference(postgres)
    .WaitFor(ingredientsDb)
    .WaitFor(recipesDb)
    .WaitFor(storageLocationsDb)
    .WaitFor(groceryListsDb)
    .WaitFor(dailyMealPlansDb)
    .WaitFor(usersDb)
    .WithEnvironment("DatabaseProvisioning__IngredientsPassword", ingredientsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__RecipesPassword", recipesDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__StorageLocationsPassword", storageLocationsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__GroceryListsPassword", groceryListsDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__DailyMealPlansPassword", dailyMealPlansDatabasePassword)
    .WithEnvironment("DatabaseProvisioning__UsersPassword", usersDatabasePassword);

var ingredient = builder.AddDotnetProject("ingredient", "../Ingredient.Api/Ingredient.Api.csproj")
    .WaitFor(ingredientsDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__Ingredient", ServiceConnectionString(postgres, "ingredients", "ingredients_app", ingredientsDatabasePassword))
    .WithHttpHealthCheck("/health");

var recipe = builder.AddDotnetProject("recipe", "../Recipe.Api/Recipe.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(recipesDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__Recipe", ServiceConnectionString(postgres, "recipes", "recipes_app", recipesDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientId", "ctrleat-recipes-service")
    .WithEnvironment("IngredientApi__ClientSecret", recipeIngredientSecret)
    .WithHttpHealthCheck("/health");

var storageLocation = builder.AddDotnetProject("storage-location", "../StorageLocation.Api/StorageLocation.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(storageLocationsDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__StorageLocation", ServiceConnectionString(postgres, "storage_locations", "storage_locations_app", storageLocationsDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientSecret", storageLocationIngredientSecret)
    .WithHttpHealthCheck("/health");

var groceryList = builder.AddDotnetProject("grocery-list", "../GroceryList.Api/GroceryList.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WaitFor(groceryListsDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__GroceryList", ServiceConnectionString(postgres, "grocery_lists", "grocery_lists_app", groceryListsDatabasePassword))
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientSecret", groceryListIngredientSecret)
    .WithHttpHealthCheck("/health");

var dailyMealPlan = builder.AddDotnetProject("daily-meal-plan", "../DailyMealPlan.Api/DailyMealPlan.Api.csproj")
    .WithReference(ingredient)
    .WithReference(recipe)
    .WaitFor(ingredient)
    .WaitFor(recipe)
    .WaitFor(dailyMealPlansDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__DailyMealPlan", ServiceConnectionString(postgres, "daily_meal_plans", "daily_meal_plans_app", dailyMealPlansDatabasePassword))
    .WithEnvironment("LookupServices__IngredientBaseUrl", "https+http://ingredient")
    .WithEnvironment("LookupServices__RecipeBaseUrl", "https+http://recipe")
    .WithEnvironment("DependencyAuthentication__ClientSecret", dailyMealPlanDependencySecret)
    .WithHttpHealthCheck("/health");

var user = builder.AddDotnetProject("user", "../User.Api/User.Api.csproj")
    .WaitFor(usersDb)
    .WaitForCompletion(databaseProvisioner)
    .WithEnvironment("Database__Provider", "PostgreSql")
    .WithEnvironment("ConnectionStrings__User", ServiceConnectionString(postgres, "users", "users_app", usersDatabasePassword))
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("razor-client", "../CtrlEat.RazorClient/CtrlEat.RazorClient.csproj")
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
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("RecipeApi__BaseUrl", "https+http://recipe")
    .WithEnvironment("StorageLocationApi__BaseUrl", "https+http://storage-location")
    .WithEnvironment("GroceryListApi__BaseUrl", "https+http://grocery-list")
    .WithEnvironment("DailyMealPlanApi__BaseUrl", "https+http://daily-meal-plan")
    .WithEnvironment("UserApi__BaseUrl", "https+http://user")
    .WithEnvironment("Authentication__ClientSecret", razorSecret)
    .WithHttpHealthCheck("/health");

builder.Build().Run();

static ReferenceExpression ServiceConnectionString(
    IResourceBuilder<PostgresServerResource> postgres,
    string database,
    string user,
    IResourceBuilder<ParameterResource> password)
{
    var endpoint = postgres.GetEndpoint("tcp");
    return ReferenceExpression.Create(
        $"Host={endpoint.Property(EndpointProperty.Host)};Port={endpoint.Property(EndpointProperty.Port)};Database={database};Username={user};Password={password}");
}
