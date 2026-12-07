using Ingredient.Api.DTOs;
using Ingredient.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Ingredient.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Produces("application/json")]
public sealed class IngredientsController(IngredientService service) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = "ingredients.read")]
    [ProducesResponseType(typeof(IReadOnlyList<IngredientResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<IngredientResponse>>> GetIngredients(
        [FromQuery] string? name,
        [FromQuery] string? foodGroup,
        CancellationToken cancellationToken) =>
        Ok(await service.SearchAsync(name, foodGroup, cancellationToken));

    [HttpGet("{id:int}")]
    [Authorize(Policy = "ingredients.read")]
    [ProducesResponseType(typeof(IngredientResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IngredientResponse>> GetIngredient(
        int id,
        CancellationToken cancellationToken)
    {
        var ingredient = await service.GetByIdAsync(id, cancellationToken);
        return ingredient is null
            ? NotFound(new { error = $"Ingredient with id {id} not found" })
            : Ok(ingredient);
    }

    [HttpPost]
    [Authorize(Policy = "ingredients.write")]
    [ProducesResponseType(typeof(IngredientResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IngredientResponse>> CreateIngredient(
        [FromBody] CreateIngredientRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { error = "Request body cannot be empty" });
        }

        try
        {
            var ingredient = await service.CreateAsync(request, cancellationToken);
            return CreatedAtAction(nameof(GetIngredient), new { id = ingredient.Id }, ingredient);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = "ingredients.write")]
    [ProducesResponseType(typeof(IngredientResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IngredientResponse>> UpdateIngredient(
        int id,
        [FromBody] CreateIngredientRequest? request,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return BadRequest(new { error = "Request body cannot be empty" });
        }

        try
        {
            var ingredient = await service.UpdateAsync(id, request, cancellationToken);
            return ingredient is null
                ? NotFound(new { error = $"Ingredient with id {id} not found" })
                : Ok(ingredient);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new { error = exception.Message });
        }
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = "ingredients.write")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteIngredient(int id, CancellationToken cancellationToken) =>
        await service.DeleteAsync(id, cancellationToken)
            ? NoContent()
            : NotFound(new { error = $"Ingredient with id {id} not found" });
}
