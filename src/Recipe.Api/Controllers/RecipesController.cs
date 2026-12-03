using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Recipe.Api.Dependencies;
using Recipe.Api.DTOs;
using Recipe.Api.Services;

namespace Recipe.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public sealed class RecipesController(RecipeService recipeService) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "recipes.read")]
    public async Task<ActionResult<IReadOnlyList<RecipeResponse>>> GetRecipes(
        [FromQuery] int? id,
        [FromQuery] string? name,
        [FromQuery] string? author,
        CancellationToken cancellationToken) =>
        Ok(await recipeService.SearchAsync(id, name, author, cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize(Policy = "recipes.read")]
    public async Task<ActionResult<RecipeResponse>> GetRecipe(int id, CancellationToken cancellationToken)
    {
        var result = await recipeService.GetByIdAsync(id, cancellationToken);
        return result is null ? NotFound(new { error = $"Recipe with id {id} not found" }) : Ok(result);
    }

    [HttpPost]
    [Authorize(Policy = "recipes.write")]
    public async Task<ActionResult<RecipeResponse>> CreateRecipe(CreateRecipeRequest request, CancellationToken cancellationToken)
    {
        var result = await recipeService.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetRecipe), new { id = result.Id }, result);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "recipes.write")]
    public async Task<ActionResult<RecipeResponse>> UpdateRecipe(int id, CreateRecipeRequest request, CancellationToken cancellationToken)
    {
        var result = await recipeService.UpdateAsync(id, request, cancellationToken);
        return result is null ? NotFound(new { error = $"Recipe with id {id} not found" }) : Ok(result);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "recipes.write")]
    public async Task<IActionResult> DeleteRecipe(int id, CancellationToken cancellationToken) =>
        await recipeService.DeleteAsync(id, cancellationToken) ? NoContent() : NotFound(new { error = $"Recipe with id {id} not found" });

    [HttpPost("{recipeId:int}/ingredients")]
    [Authorize(Policy = "recipes.write")]
    public async Task<ActionResult<RecipeResponse>> AddIngredient(int recipeId, RecipeIngredientRequest request, CancellationToken cancellationToken)
    {
        var result = await recipeService.AddIngredientAsync(recipeId, request, cancellationToken);
        return result is null ? NotFound(new { error = $"Recipe with id {recipeId} not found" }) : Ok(result);
    }

    [HttpDelete("{recipeId:int}/ingredients/{ingredientId:int}")]
    [Authorize(Policy = "recipes.write")]
    public async Task<ActionResult<RecipeResponse>> RemoveIngredient(int recipeId, int ingredientId, CancellationToken cancellationToken)
    {
        var result = await recipeService.RemoveIngredientAsync(recipeId, ingredientId, cancellationToken);
        return result is null ? NotFound(new { error = $"Recipe with id {recipeId} not found" }) : Ok(result);
    }
}
