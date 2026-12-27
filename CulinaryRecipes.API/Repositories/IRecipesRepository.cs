using CulinaryRecipes.API.Models;

namespace CulinaryRecipes.API.Repositories
{
    public interface IRecipesRepository : IGenericRepository<Recipes>
    {
        Task<List<Recipes>> GetFilteredAsync(string[]? tags = null, string? category = null, bool? publishedOnly = null, string? userNick = "", string? content = "", string? language = null);
        Task<List<Recipes>> GetFavoritesAsync(string? userId, string[]? tags = null, string? category = null, bool? publishedOnly = null, string? content = "", string? language = null);
        List<string> GetCategories(string? searchText, string? language = null);
        Task<List<string>> GetTagsAsync(bool? publishedOnly = null, string? userNick = "", string? language = null);
        Task<List<string>> GetFavoritesTagsAsync(string? userId, bool? publishedOnly = null, string? language = null);
        Task<bool> LikeRecipeToggleAsync(string recipeId, string userId);
    }
}
