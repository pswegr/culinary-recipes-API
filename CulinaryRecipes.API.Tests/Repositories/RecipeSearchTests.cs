using CulinaryRecipes.API.Models;
using CulinaryRecipes.API.Repositories;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using Xunit;

namespace CulinaryRecipes.API.Tests.Repositories
{
    public class RecipeSearchTests
    {
        private readonly Recipes recipe = new()
        {
            language = "en", title = "Soup", category = "Lunch", tags = ["easy"], createdBy = "chef",
            translations = [new RecipeTranslation
            {
                language = "pl", title = "Zupa", category = "Obiad", tags = ["łatwe"],
                ingredients = [new Ingredient { name = "marchew", quantity = "2" }],
                instructions = ["Ugotuj."]
            }]
        };

        [Fact]
        public void SearchUsesOnlyTheSelectedVersionAndKeepsTheOriginalRecipe()
        {
            var result = RecipeSearch.InLanguage("pl").Compile()(recipe);

            Assert.Same(recipe, result.Recipe);
            Assert.Equal("Obiad", result.Version.category);
            Assert.Equal("łatwe", Assert.Single(result.Version.tags));
            foreach (var text in new[] { "ZUPA", "obiad", "łatwe", "marchew", "ugotuj", "chef" })
                Assert.True(RecipeSearch.Matches(text).Compile()(result), text);
            foreach (var text in new[] { "Soup", "Lunch", "easy" })
                Assert.False(RecipeSearch.Matches(text).Compile()(result), text);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("en")]
        [InlineData("de")]
        public void MissingTranslationUsesThePrimaryVersion(string? language)
        {
            var result = RecipeSearch.InLanguage(language).Compile()(recipe);
            Assert.Same(recipe, result.Version);
        }

        [Fact]
        public void LegacyRecipesDoNotRequireATranslationsArray()
        {
            var legacy = new Recipes { title = "Soup", translations = null! };
            var result = RecipeSearch.InLanguage("pl").Compile()(legacy);
            Assert.Same(legacy, result.Version);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("pl")]
        public void MongoCanRenderTheSearchProjectionAndReturnTheOriginal(string? language)
        {
            var pipeline = new EmptyPipelineDefinition<Recipes>()
                .Project(RecipeSearch.InLanguage(language))
                .Match(RecipeSearch.Matches("soup"))
                .Project(x => x.Recipe);

            var stages = pipeline.Render(BsonSerializer.LookupSerializer<Recipes>(), BsonSerializer.SerializerRegistry).Documents;
            Assert.Equal("$$ROOT", stages[0]["$project"]["Recipe"].AsString);
            Assert.Contains("Version.title", stages[1]["$match"].ToString());
            Assert.Contains("$Recipe", stages[2]["$project"].ToString());
        }
    }
}
