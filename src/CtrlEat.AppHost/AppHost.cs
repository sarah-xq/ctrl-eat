var builder = DistributedApplication.CreateBuilder(args);

var razorSecret = builder.AddParameter("razor-client-secret", secret: true);
var recipeIngredientSecret = builder.AddParameter("recipe-ingredient-client-secret", secret: true);
var storageLocationIngredientSecret = builder.AddParameter("storage-location-ingredient-client-secret", secret: true);
var groceryListIngredientSecret = builder.AddParameter("grocery-list-ingredient-client-secret", secret: true);
var dailyMealPlanDependencySecret = builder.AddParameter("daily-meal-plan-dependency-client-secret", secret: true);

var ingredient = builder.AddDotnetProject("ingredient", "../Ingredient.Api/Ingredient.Api.csproj")
    .WithHttpHealthCheck("/health");

var recipe = builder.AddDotnetProject("recipe", "../Recipe.Api/Recipe.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientId", "ctrleat-recipes-service")
    .WithEnvironment("IngredientApi__ClientSecret", recipeIngredientSecret)
    .WithHttpHealthCheck("/health");

var storageLocation = builder.AddDotnetProject("storage-location", "../StorageLocation.Api/StorageLocation.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientSecret", storageLocationIngredientSecret)
    .WithHttpHealthCheck("/health");

var groceryList = builder.AddDotnetProject("grocery-list", "../GroceryList.Api/GroceryList.Api.csproj")
    .WithReference(ingredient)
    .WaitFor(ingredient)
    .WithEnvironment("IngredientApi__BaseUrl", "https+http://ingredient")
    .WithEnvironment("IngredientApi__ClientSecret", groceryListIngredientSecret)
    .WithHttpHealthCheck("/health");

var dailyMealPlan = builder.AddDotnetProject("daily-meal-plan", "../DailyMealPlan.Api/DailyMealPlan.Api.csproj")
    .WithReference(ingredient)
    .WithReference(recipe)
    .WaitFor(ingredient)
    .WaitFor(recipe)
    .WithEnvironment("LookupServices__IngredientBaseUrl", "https+http://ingredient")
    .WithEnvironment("LookupServices__RecipeBaseUrl", "https+http://recipe")
    .WithEnvironment("DependencyAuthentication__ClientSecret", dailyMealPlanDependencySecret)
    .WithHttpHealthCheck("/health");

var user = builder.AddDotnetProject("user", "../User.Api/User.Api.csproj")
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
