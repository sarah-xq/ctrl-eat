namespace CtrlEat.Contracts;

public sealed record StoredIngredientResponse(int Id, string Name, string FoodGroup, decimal Calories);
