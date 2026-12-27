using CloudinaryDotNet.Actions;
using CulinaryRecipes.API.Controllers;
using CulinaryRecipes.API.Features.Recipes.Commands;
using CulinaryRecipes.API.Features.Recipes.Handlers;
using CulinaryRecipes.API.Features.Recipes.Queries;
using CulinaryRecipes.API.Features.Recipes.Results;
using CulinaryRecipes.API.Mediation;
using CulinaryRecipes.API.Models;
using CulinaryRecipes.API.Repositories;
using CulinaryRecipes.API.Services.Interfaces;
using CulinaryRecipes.API.UnitOfWork;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using System.Text.Json;
using Xunit;

namespace CulinaryRecipes.API.Tests.Handlers
{
    public class RecipesHandlersTests
    {
        [Fact]
        public async Task GetRecipesQueryHandler_ForwardsArguments()
        {
            var repo = new FakeRecipesRepository
            {
                GetFilteredReturn = new List<Recipes> { CreateRecipe("1") }
            };
            var handler = new GetRecipesQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetRecipesQuery(new[] { "tag" }, "cat", "text", true, "nick", "pl"), default);

            Assert.Single(result);
            Assert.Equal("1", result[0].id);
            Assert.True(repo.LastGetFilteredArgs.HasValue);
            Assert.Equal("pl", repo.LastLanguage);
            var args = repo.LastGetFilteredArgs.Value;
            Assert.Equal(new[] { "tag" }, args.Tags);
            Assert.Equal("cat", args.Category);
            Assert.True(args.PublishedOnly == true);
            Assert.Equal("nick", args.UserNick);
            Assert.Equal("text", args.Content);
        }

        [Fact]
        public async Task GetFavoritesQueryHandler_ForwardsArguments()
        {
            var repo = new FakeRecipesRepository
            {
                GetFavoritesReturn = new List<Recipes> { CreateRecipe("2") }
            };
            var handler = new GetFavoritesQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetFavoritesQuery("user", new[] { "tag" }, "cat", "text", true, "en"), default);

            Assert.Single(result);
            Assert.Equal("2", result[0].id);
            Assert.True(repo.LastGetFavoritesArgs.HasValue);
            Assert.Equal("en", repo.LastLanguage);
            var args = repo.LastGetFavoritesArgs.Value;
            Assert.Equal("user", args.UserId);
            Assert.Equal(new[] { "tag" }, args.Tags);
            Assert.Equal("cat", args.Category);
            Assert.Equal("text", args.Content);
            Assert.True(args.PublishedOnly == true);
        }

        [Fact]
        public async Task GetRecipeByIdQueryHandler_ReturnsRecipe()
        {
            var repo = new FakeRecipesRepository
            {
                GetByIdReturn = CreateRecipe("recipe-id")
            };
            var handler = new GetRecipeByIdQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetRecipeByIdQuery("recipe-id"), default);

            Assert.NotNull(result);
            Assert.Equal("recipe-id", result!.id);
            Assert.Equal("recipe-id", repo.LastGetByIdId);
        }

        [Fact]
        public async Task GetCategoriesQueryHandler_ReturnsCategories()
        {
            var repo = new FakeRecipesRepository
            {
                CategoriesReturn = new List<string> { "cat1", "cat2" }
            };
            var handler = new GetCategoriesQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetCategoriesQuery("cat", "pl"), default);

            Assert.Equal(2, result.Count);
            Assert.Equal("cat", repo.LastCategoriesSearchText);
            Assert.Equal("pl", repo.LastLanguage);
        }

        [Fact]
        public async Task GetTagsQueryHandler_ReturnsTags()
        {
            var repo = new FakeRecipesRepository
            {
                TagsReturn = new List<string> { "tag1", "tag2" }
            };
            var handler = new GetTagsQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetTagsQuery(true, "nick", "pl"), default);

            Assert.Equal(2, result.Count);
            Assert.Equal(true, repo.LastGetTagsPublishedOnly);
            Assert.Equal("nick", repo.LastGetTagsUserNick);
            Assert.Equal("pl", repo.LastLanguage);
        }

        [Fact]
        public async Task GetFavoritesTagsQueryHandler_ReturnsTags()
        {
            var repo = new FakeRecipesRepository
            {
                FavoritesTagsReturn = new List<string> { "tag1" }
            };
            var handler = new GetFavoritesTagsQueryHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new GetFavoritesTagsQuery("user", true, "en"), default);

            Assert.Single(result);
            Assert.Equal("user", repo.LastGetFavoritesTagsUserId);
            Assert.Equal(true, repo.LastGetFavoritesTagsPublishedOnly);
            Assert.Equal("en", repo.LastLanguage);
        }

        [Theory]
        [InlineData(null, "recipe", "invalid")]
        [InlineData("  ", "recipe", "invalid")]
        [InlineData("not-json", "recipe", "invalid")]
        [InlineData("null", "recipe", "invalid")]
        [InlineData("""{"servings":1.5}""", "servings", "positiveInteger")]
        [InlineData("""{"preparationTime":null}""", "preparationTime", "nonNegativeInteger")]
        [InlineData("""{"cookingTime":2147483648}""", "cookingTime", "nonNegativeInteger")]
        [InlineData("""{"ingredients":[{"quantity":1}]}""", "ingredients", "invalid")]
        [InlineData("""{"instructions":["Mix",false]}""", "instructions", "invalid")]
        [InlineData("""{"language":42}""", "language", "invalid")]
        [InlineData("""{"translations":[{"ingredients":[{"quantity":1}]}]}""", "translations", "invalid")]
        public async Task UpsertRecipeCommandHandler_ReportsInvalidJson(string? json, string field, string code)
        {
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(new FakeRecipesRepository()), new FakePhotoService());

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.BadRequest, result.Status);
            Assert.Equal(code, Assert.Single(result.Errors[field]));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("1")]
        public async Task Upsert_ReportsFieldErrorsBeforeUploadsOrWrites(string? id)
        {
            var repo = new FakeRecipesRepository { GetByIdReturn = CreateRecipe("1") };
            var unitOfWork = new FakeUnitOfWork(repo);
            var photos = new FakePhotoService();
            using var services = new ServiceCollection()
                .AddSingleton<IRequestHandler<UpsertRecipeCommand, UpsertRecipeResult>>(
                    new UpsertRecipeCommandHandler(unitOfWork, photos))
                .BuildServiceProvider();
            var controller = new RecipesController(new Mediator(services))
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
            };
            var json = JsonSerializer.Serialize(new Recipes
            {
                id = id, title = " ", description = "\t", category = "\n",
                servings = 0, preparationTime = -1, cookingTime = -1
            });
            var photo = new FormFile(Stream.Null, 0, 0, "photo", "recipe.jpg");

            var response = Assert.IsAssignableFrom<ObjectResult>(await controller.Upsert(json, photo));

            Assert.Equal(StatusCodes.Status400BadRequest, response.StatusCode);
            var errors = Assert.IsType<ValidationProblemDetails>(response.Value).Errors;
            Assert.Equal(8, errors.Count);
            foreach (var field in new[] { "title", "description", "category", "ingredients", "instructions" })
                Assert.Equal("required", Assert.Single(errors[field]));
            Assert.Equal("positiveInteger", Assert.Single(errors["servings"]));
            Assert.Equal("nonNegativeInteger", Assert.Single(errors["preparationTime"]));
            Assert.Equal("nonNegativeInteger", Assert.Single(errors["cookingTime"]));
            Assert.Equal(0, photos.UploadCallCount);
            Assert.Equal(0, repo.InsertCallCount);
            Assert.Equal(0, repo.ReplaceCallCount);
            Assert.Equal(0, unitOfWork.SaveChangesCallCount);
        }

        [Fact]
        public async Task UpsertRecipeCommandHandler_RejectsMissingDurationsAndInvalidListItems()
        {
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(new FakeRecipesRepository()), new FakePhotoService());
            const string json = """
                {
                  "title":"Title", "category":"Dinner", "description":"Soup", "servings":1,
                  "ingredients":[{"name":"salt", "quantity":"1"}, {"name":"water", "quantity":"  "}],
                  "instructions":["Mix", " "]
                }
                """;

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.BadRequest, result.Status);
            Assert.Equal("nonNegativeInteger", Assert.Single(result.Errors["preparationTime"]));
            Assert.Equal("nonNegativeInteger", Assert.Single(result.Errors["cookingTime"]));
            Assert.Equal("invalid", Assert.Single(result.Errors["ingredients"]));
            Assert.Equal("invalid", Assert.Single(result.Errors["instructions"]));
        }

        [Theory]
        [InlineData("""{"language":"fr"}""", "language", "invalid")]
        [InlineData("""{"language":""}""", "language", "invalid")]
        [InlineData("""{"translations":[{"language":"en"}]}""", "language", "required")]
        [InlineData("""{"language":"pl","translations":null}""", "translations", "invalid")]
        [InlineData("""{"language":"pl","translations":[null]}""", "translations", "invalid")]
        [InlineData("""{"language":"pl","translations":[{}]}""", "translations", "invalid")]
        [InlineData("""{"language":"pl","translations":[{"language":"de"}]}""", "translations", "invalid")]
        [InlineData("""{"language":"pl","translations":[{"language":"pl"}]}""", "translations", "invalid")]
        [InlineData("""{"language":"pl","translations":[{"language":"en"},{"language":"en"}]}""", "translations", "invalid")]
        public async Task Upsert_RejectsInvalidLanguageSelection(string json, string field, string code)
        {
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(new FakeRecipesRepository()), new FakePhotoService());
            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.BadRequest, result.Status);
            Assert.Equal(code, Assert.Single(result.Errors[field]));
        }

        [Fact]
        public async Task Upsert_ReportsIncompleteTranslationBeforeUploadOrWrite()
        {
            var recipe = CreateRecipe("1");
            recipe.language = "en";
            recipe.translations = [new RecipeTranslation
            {
                language = "pl", title = "  ",
                ingredients = [new Ingredient { name = "sól", quantity = " " }],
                instructions = [" "]
            }];
            var repository = new FakeRecipesRepository { GetByIdReturn = CreateRecipe("1", "nick") };
            var photos = new FakePhotoService();
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(repository), photos);
            var photo = new FormFile(Stream.Null, 0, 0, "photo", "recipe.jpg");

            var result = await handler.Handle(new UpsertRecipeCommand(JsonSerializer.Serialize(recipe), photo, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.BadRequest, result.Status);
            Assert.Equal(5, result.Errors.Count);
            foreach (var field in new[] { "title", "description", "category" })
                Assert.Equal("required", Assert.Single(result.Errors[$"translations.pl.{field}"]));
            Assert.Equal("invalid", Assert.Single(result.Errors["translations.pl.ingredients"]));
            Assert.Equal("invalid", Assert.Single(result.Errors["translations.pl.instructions"]));
            Assert.Equal(0, photos.UploadCallCount);
            Assert.Equal(0, repository.ReplaceCallCount);
        }

        [Fact]
        public async Task Upsert_PersistsMultipleLanguagesAndCanEditOrRemoveTranslations()
        {
            var repository = new FakeRecipesRepository();
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(repository), new FakePhotoService());
            var recipe = CreateRecipe(null);
            recipe.language = "en";
            recipe.translations = [new RecipeTranslation
            {
                language = "pl", title = "Zupa", description = "Prosta zupa", category = "Obiad",
                ingredients = [new Ingredient { name = "sól", quantity = "1", unit = "łyżeczka" }],
                instructions = ["Wymieszaj."], tags = ["szybkie"]
            }];

            var result = await handler.Handle(new UpsertRecipeCommand(JsonSerializer.Serialize(recipe), null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.Created, result.Status);
            var saved = BsonSerializer.Deserialize<Recipes>(repository.LastInserted!.ToBson());
            Assert.Equal("en", saved.language);
            Assert.Equal("title", saved.title);
            var translation = Assert.Single(saved.translations);
            Assert.Equal("pl", translation.language);
            Assert.Equal("Zupa", translation.title);
            Assert.Equal("Prosta zupa", translation.description);
            Assert.Equal("Obiad", translation.category);
            Assert.Equal("sól", Assert.Single(translation.ingredients).name);
            Assert.Equal("Wymieszaj.", Assert.Single(translation.instructions));
            Assert.Equal("szybkie", Assert.Single(translation.tags));

            repository.GetByIdReturn = saved;
            recipe.id = "1";
            recipe.translations[0].title = "Nowa zupa";
            result = await handler.Handle(new UpsertRecipeCommand(JsonSerializer.Serialize(recipe), null, "nick", false), default);
            Assert.Equal(UpsertRecipeStatus.Updated, result.Status);
            Assert.Equal("Nowa zupa", Assert.Single(repository.LastReplaced!.translations).title);

            recipe.translations.Clear();
            result = await handler.Handle(new UpsertRecipeCommand(JsonSerializer.Serialize(recipe), null, "nick", false), default);
            Assert.Equal(UpsertRecipeStatus.Updated, result.Status);
            Assert.Empty(repository.LastReplaced!.translations);
        }

        [Fact]
        public async Task Upsert_LegacyEditPreservesLanguages()
        {
            var existing = CreateRecipe("1", "nick");
            existing.language = "pl";
            existing.translations = [new RecipeTranslation { language = "en", title = "Soup" }];
            var repository = new FakeRecipesRepository { GetByIdReturn = existing };
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(repository), new FakePhotoService());
            const string json = """
                {
                  "id":"1","title":"Zupa","description":"Szybka zupa","category":"Obiad",
                  "servings":1,"preparationTime":5,"cookingTime":10,
                  "ingredients":[{"name":"sól","quantity":"1"}],"instructions":["Wymieszaj."]
                }
                """;

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);
            Assert.Equal(UpsertRecipeStatus.Updated, result.Status);
            Assert.Equal("pl", repository.LastReplaced!.language);
            Assert.Equal("Zupa", repository.LastReplaced.title);
            Assert.Equal("Soup", Assert.Single(repository.LastReplaced.translations).title);
        }

        [Fact]
        public async Task UpsertRecipeCommandHandler_ReturnsNotFound_WhenUpdatingMissingRecipe()
        {
            var repo = new FakeRecipesRepository { GetByIdReturn = null };
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(repo), new FakePhotoService());
            var json = JsonSerializer.Serialize(CreateRecipe("1"));

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", true), default);

            Assert.Equal(UpsertRecipeStatus.NotFound, result.Status);
        }

        [Fact]
        public async Task UpsertRecipeCommandHandler_ReturnsUnauthorized_WhenNotOwner()
        {
            var repo = new FakeRecipesRepository
            {
                GetByIdReturn = CreateRecipe("1", createdBy: "other")
            };
            var handler = new UpsertRecipeCommandHandler(new FakeUnitOfWork(repo), new FakePhotoService());
            var json = JsonSerializer.Serialize(CreateRecipe("1"));

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.Unauthorized, result.Status);
        }

        [Fact]
        public async Task UpsertRecipeCommandHandler_UpdatesRecipe_WhenOwner()
        {
            var existing = CreateRecipe("1", createdBy: "nick");
            existing.LikedByUsers.Add("user-1");

            var repo = new FakeRecipesRepository
            {
                GetByIdReturn = existing
            };
            var unitOfWork = new FakeUnitOfWork(repo);
            var handler = new UpsertRecipeCommandHandler(unitOfWork, new FakePhotoService());
            var json = JsonSerializer.Serialize(CreateRecipe("1"));

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.Updated, result.Status);
            Assert.Equal(1, repo.ReplaceCallCount);
            Assert.Equal("1", repo.LastReplacedId);
            Assert.NotNull(repo.LastReplaced);
            Assert.Contains("user-1", repo.LastReplaced!.LikedByUsers);
            Assert.Equal("nick", repo.LastReplaced.updatedBy);
            Assert.NotNull(repo.LastReplaced.updatedAt);
            Assert.Equal(1, unitOfWork.SaveChangesCallCount);
        }

        [Fact]
        public async Task UpsertRecipeCommandHandler_CreatesRecipe_WhenNew()
        {
            var repo = new FakeRecipesRepository();
            var unitOfWork = new FakeUnitOfWork(repo);
            var handler = new UpsertRecipeCommandHandler(unitOfWork, new FakePhotoService());
            var recipe = CreateRecipe(id: null);
            recipe.preparationTime = 0;
            recipe.cookingTime = 0;
            recipe.ingredients = [new Ingredient { name = "salt", quantity = "to taste" }];
            var json = JsonSerializer.Serialize(recipe);

            var result = await handler.Handle(new UpsertRecipeCommand(json, null, "nick", false), default);

            Assert.Equal(UpsertRecipeStatus.Created, result.Status);
            Assert.Equal(1, repo.InsertCallCount);
            Assert.Equal(1, unitOfWork.SaveChangesCallCount);
            Assert.NotNull(result.Recipe);
            Assert.Equal("nick", result.Recipe!.createdBy);
            Assert.True(result.Recipe.isActive);
            Assert.NotNull(result.Recipe.photo);
            Assert.Equal(string.Empty, result.Recipe.photo!.url);
        }

        [Fact]
        public async Task DeleteRecipeCommandHandler_ReturnsFalse_WhenMissing()
        {
            var repo = new FakeRecipesRepository { GetByIdReturn = null };
            var handler = new DeleteRecipeCommandHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new DeleteRecipeCommand("missing"), default);

            Assert.False(result);
            Assert.Equal(0, repo.ReplaceCallCount);
        }

        [Fact]
        public async Task DeleteRecipeCommandHandler_SoftDeletes_WhenFound()
        {
            var repo = new FakeRecipesRepository { GetByIdReturn = CreateRecipe("1") };
            var unitOfWork = new FakeUnitOfWork(repo);
            var handler = new DeleteRecipeCommandHandler(unitOfWork);

            var result = await handler.Handle(new DeleteRecipeCommand("1"), default);

            Assert.True(result);
            Assert.Equal(1, repo.ReplaceCallCount);
            Assert.NotNull(repo.LastReplaced);
            Assert.False(repo.LastReplaced!.isActive);
            Assert.Equal(1, unitOfWork.SaveChangesCallCount);
        }

        [Fact]
        public async Task LikeRecipeToggleCommandHandler_ReturnsRepositoryResult()
        {
            var repo = new FakeRecipesRepository { LikeToggleReturn = true };
            var handler = new LikeRecipeToggleCommandHandler(new FakeUnitOfWork(repo));

            var result = await handler.Handle(new LikeRecipeToggleCommand("recipe", "user"), default);

            Assert.True(result);
            Assert.Equal("recipe", repo.LastLikeToggleRecipeId);
            Assert.Equal("user", repo.LastLikeToggleUserId);
        }

        private static Recipes CreateRecipe(string? id, string? createdBy = null)
        {
            return new Recipes
            {
                id = id,
                title = "title",
                description = "description",
                preparationTime = 1,
                cookingTime = 2,
                servings = 3,
                category = "category",
                imageUrl = "image",
                ingredients = new List<Ingredient>
                {
                    new Ingredient { name = "salt", quantity = "1", unit = "tsp" }
                },
                instructions = new List<string> { "step" },
                tags = new List<string> { "tag" },
                createdBy = createdBy ?? string.Empty,
                updatedBy = string.Empty,
                createdAt = null,
                updatedAt = null,
                photo = new Photo { url = string.Empty, publicId = string.Empty, mainColor = string.Empty },
                published = true,
                isActive = true,
                LikedByUsers = new List<string>()
            };
        }
    }

    internal sealed class FakeUnitOfWork : IUnitOfWork
    {
        public FakeUnitOfWork(IRecipesRepository recipes)
        {
            Recipes = recipes;
        }

        public IRecipesRepository Recipes { get; }

        public int SaveChangesCallCount { get; private set; }

        public Task SaveChangesAsync()
        {
            SaveChangesCallCount++;
            return Task.CompletedTask;
        }
    }

    internal sealed class FakePhotoService : IPhotoService
    {
        public int UploadCallCount { get; private set; }

        public Task<ImageUploadResult> UploadPhotoAsync(IFormFile file)
        {
            UploadCallCount++;
            return Task.FromResult(new ImageUploadResult());
        }
    }

    internal sealed class FakeRecipesRepository : IRecipesRepository
    {
        public string? LastLanguage { get; private set; }
        public List<Recipes> GetFilteredReturn { get; set; } = new();
        public (string[]? Tags, string? Category, bool? PublishedOnly, string? UserNick, string? Content)? LastGetFilteredArgs { get; private set; }

        public List<Recipes> GetFavoritesReturn { get; set; } = new();
        public (string? UserId, string[]? Tags, string? Category, bool? PublishedOnly, string? Content)? LastGetFavoritesArgs { get; private set; }

        public Recipes? GetByIdReturn { get; set; }
        public string? LastGetByIdId { get; private set; }

        public List<string> CategoriesReturn { get; set; } = new();
        public string? LastCategoriesSearchText { get; private set; }

        public List<string> TagsReturn { get; set; } = new();
        public bool? LastGetTagsPublishedOnly { get; private set; }
        public string? LastGetTagsUserNick { get; private set; }

        public List<string> FavoritesTagsReturn { get; set; } = new();
        public string? LastGetFavoritesTagsUserId { get; private set; }
        public bool? LastGetFavoritesTagsPublishedOnly { get; private set; }

        public bool LikeToggleReturn { get; set; }
        public string? LastLikeToggleRecipeId { get; private set; }
        public string? LastLikeToggleUserId { get; private set; }

        public int InsertCallCount { get; private set; }
        public Recipes? LastInserted { get; private set; }

        public int ReplaceCallCount { get; private set; }
        public string? LastReplacedId { get; private set; }
        public Recipes? LastReplaced { get; private set; }

        public Task<Recipes?> GetByIdAsync(string id)
        {
            LastGetByIdId = id;
            return Task.FromResult(GetByIdReturn);
        }

        public Task<List<Recipes>> GetAsync(FilterDefinition<Recipes> filter)
        {
            return Task.FromResult(new List<Recipes>());
        }

        public Task InsertAsync(Recipes entity)
        {
            InsertCallCount++;
            LastInserted = entity;
            return Task.CompletedTask;
        }

        public Task ReplaceAsync(string id, Recipes entity)
        {
            ReplaceCallCount++;
            LastReplacedId = id;
            LastReplaced = entity;
            return Task.CompletedTask;
        }

        public Task UpdateAsync(FilterDefinition<Recipes> filter, UpdateDefinition<Recipes> update)
        {
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string id)
        {
            return Task.CompletedTask;
        }

        public Task<List<Recipes>> GetFilteredAsync(string[]? tags = null, string? category = null, bool? publishedOnly = null, string? userNick = "", string? content = "", string? language = null)
        {
            LastLanguage = language;
            LastGetFilteredArgs = (tags, category, publishedOnly, userNick, content);
            return Task.FromResult(GetFilteredReturn);
        }

        public Task<List<Recipes>> GetFavoritesAsync(string? userId, string[]? tags = null, string? category = null, bool? publishedOnly = null, string? content = "", string? language = null)
        {
            LastLanguage = language;
            LastGetFavoritesArgs = (userId, tags, category, publishedOnly, content);
            return Task.FromResult(GetFavoritesReturn);
        }

        public List<string> GetCategories(string? searchText, string? language = null)
        {
            LastLanguage = language;
            LastCategoriesSearchText = searchText;
            return CategoriesReturn;
        }

        public Task<List<string>> GetTagsAsync(bool? publishedOnly = null, string? userNick = "", string? language = null)
        {
            LastLanguage = language;
            LastGetTagsPublishedOnly = publishedOnly;
            LastGetTagsUserNick = userNick;
            return Task.FromResult(TagsReturn);
        }

        public Task<List<string>> GetFavoritesTagsAsync(string? userId, bool? publishedOnly = null, string? language = null)
        {
            LastLanguage = language;
            LastGetFavoritesTagsUserId = userId;
            LastGetFavoritesTagsPublishedOnly = publishedOnly;
            return Task.FromResult(FavoritesTagsReturn);
        }

        public Task<bool> LikeRecipeToggleAsync(string recipeId, string userId)
        {
            LastLikeToggleRecipeId = recipeId;
            LastLikeToggleUserId = userId;
            return Task.FromResult(LikeToggleReturn);
        }
    }
}
