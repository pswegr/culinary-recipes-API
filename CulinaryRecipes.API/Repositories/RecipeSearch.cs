using CulinaryRecipes.API.Models;
using System.Linq.Expressions;
using System.Text.RegularExpressions;

namespace CulinaryRecipes.API.Repositories
{
    // Mongo projects one language for filtering while keeping the original document for the response.
    public sealed class RecipeSearch
    {
        public required Recipes Recipe { get; init; }
        public required RecipeTranslation Version { get; init; }

        public static Expression<Func<Recipes, RecipeSearch>> InLanguage(string? language)
        {
            var requested = RecipeTranslation.IsSupportedLanguage(language) ? language : null;
            return r => new RecipeSearch
            {
                Recipe = r,
                // Older Mongo documents may have no translations array.
                Version = (r.translations ?? new List<RecipeTranslation>()).FirstOrDefault(t => t.language == requested) ?? r
            };
        }

        public static Expression<Func<RecipeSearch, bool>> Matches(string content)
        {
            var pattern = new Regex(Regex.Escape(content), RegexOptions.IgnoreCase);
            return x => pattern.IsMatch(x.Version.title)
                || pattern.IsMatch(x.Version.description)
                || pattern.IsMatch(x.Version.category)
                || (x.Recipe.createdBy != null && pattern.IsMatch(x.Recipe.createdBy))
                || x.Version.instructions.Any(step => pattern.IsMatch(step))
                || x.Version.tags.Any(tag => pattern.IsMatch(tag))
                || x.Version.ingredients.Any(item => pattern.IsMatch(item.name) || pattern.IsMatch(item.quantity));
        }
    }
}
