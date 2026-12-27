using CulinaryRecipes.API.Mediation;

namespace CulinaryRecipes.API.Features.Recipes.Queries
{
    public sealed record GetTagsQuery(bool? PublishedOnly = null, string? UserNick = "", string? Language = null) : IRequest<List<string>>;
}
