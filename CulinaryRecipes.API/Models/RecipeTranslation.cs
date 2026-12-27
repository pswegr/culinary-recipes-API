namespace CulinaryRecipes.API.Models
{
    public class RecipeTranslation
    {
        // The primary version of a legacy recipe may have no language yet.
        public string? language { get; set; }
        public string title { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
        public string category { get; set; } = string.Empty;
        public List<Ingredient> ingredients { get; set; } = new();
        public List<string> instructions { get; set; } = new();
        public List<string> tags { get; set; } = new();

        public static bool IsSupportedLanguage(string? language) => language is "en" or "pl";
    }
}
