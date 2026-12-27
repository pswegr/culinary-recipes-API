using CulinaryRecipes.API.Data.Dao;
using CulinaryRecipes.API.Models;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using System.Text.RegularExpressions;

namespace CulinaryRecipes.API.Repositories
{
    public class RecipesRepository : MongoGenericRepository<Recipes>, IRecipesRepository
    {
        private readonly IGenericDao<Recipes> _dao;

        public RecipesRepository(IGenericDao<Recipes> dao) : base(dao)
        {
            _dao = dao;
        }

        public Task<List<Recipes>> GetFilteredAsync(string[]? tags = null, string? category = null, bool? publishedOnly = null, string? userNick = "", string? content = "", string? language = null)
        {
            return FindRecipes(ActiveRecipes(publishedOnly, userNick), tags, category, content, language);
        }

        public Task<List<Recipes>> GetFavoritesAsync(string? userId, string[]? tags = null, string? category = null, bool? publishedOnly = null, string? content = "", string? language = null)
        {
            return FindRecipes(ActiveRecipes(publishedOnly, userId: userId), tags, category, content, language);
        }

        public List<string> GetCategories(string? searchText, string? language = null)
        {
            var categories = _dao.Collection.AsQueryable()
                .Select(RecipeSearch.InLanguage(language))
                .Select(x => x.Version.category)
                .Where(category => !string.IsNullOrEmpty(category));
            if (!string.IsNullOrEmpty(searchText))
            {
                categories = categories.Where(category => category == searchText);
            }
            return categories.Distinct().ToList();
        }

        public Task<List<string>> GetTagsAsync(bool? publishedOnly = null, string? userNick = "", string? language = null)
        {
            return FindTags(ActiveRecipes(publishedOnly, userNick), language);
        }

        public Task<List<string>> GetFavoritesTagsAsync(string? userId, bool? publishedOnly = null, string? language = null)
        {
            return FindTags(ActiveRecipes(publishedOnly, userId: userId), language);
        }

        public async Task<bool> LikeRecipeToggleAsync(string recipeId, string userId)
        {
            var recipe = await _dao.Collection.Find(x => x.id == recipeId).FirstOrDefaultAsync();
            if (recipe == null)
            {
                return false;
            }

            var filter = Builders<Recipes>.Filter.Eq(r => r.id, recipeId);
            UpdateDefinition<Recipes> update;

            if (recipe.LikedByUsers.Contains(userId))
            {
                update = Builders<Recipes>.Update.Pull(r => r.LikedByUsers, userId);
            }
            else
            {
                update = Builders<Recipes>.Update.AddToSet(r => r.LikedByUsers, userId);
            }

            await _dao.Collection.UpdateOneAsync(filter, update);
            return true;
        }

        private IMongoQueryable<Recipes> ActiveRecipes(bool? publishedOnly, string? userNick = null, string? userId = null)
        {
            var recipes = _dao.Collection.AsQueryable().Where(r => r.isActive);
            if (publishedOnly == true)
            {
                recipes = recipes.Where(r => r.published);
            }
            if (!string.IsNullOrEmpty(userNick))
            {
                recipes = recipes.Where(r => r.createdBy == userNick);
            }
            if (!string.IsNullOrEmpty(userId))
            {
                var user = new Regex(userId, RegexOptions.IgnoreCase);
                recipes = recipes.Where(r => r.LikedByUsers.Any(id => user.IsMatch(id)));
            }
            return recipes;
        }

        private static Task<List<string>> FindTags(IMongoQueryable<Recipes> recipes, string? language)
        {
            return recipes.Select(RecipeSearch.InLanguage(language))
                .SelectMany(x => x.Version.tags)
                .Distinct()
                .ToListAsync();
        }

        private static Task<List<Recipes>> FindRecipes(
            IMongoQueryable<Recipes> recipes, string[]? tags, string? category, string? content, string? language)
        {
            if (tags is not { Length: > 0 } && string.IsNullOrEmpty(category) && string.IsNullOrEmpty(content))
            {
                return recipes.ToListAsync();
            }

            var results = recipes.Select(RecipeSearch.InLanguage(language));
            if (tags is { Length: > 0 })
            {
                results = results.Where(x => tags.All(tag => x.Version.tags.Contains(tag)));
            }
            if (!string.IsNullOrEmpty(category))
            {
                results = results.Where(x => x.Version.category == category);
            }
            if (!string.IsNullOrEmpty(content))
            {
                results = results.Where(RecipeSearch.Matches(content));
            }
            return results.Select(x => x.Recipe).ToListAsync();
        }
    }
}
