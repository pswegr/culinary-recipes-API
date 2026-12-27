using CulinaryRecipes.API.Mediation;

namespace CulinaryRecipes.API.Features.Recipes.Queries
{
    public sealed record GetCategoriesQuery(string? SearchText, string? Language = null) : IRequest<List<string>>;
}
