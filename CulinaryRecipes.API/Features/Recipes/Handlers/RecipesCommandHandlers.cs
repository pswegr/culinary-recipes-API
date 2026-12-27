using CloudinaryDotNet.Actions;
using CulinaryRecipes.API.Features.Recipes.Commands;
using CulinaryRecipes.API.Features.Recipes.Results;
using CulinaryRecipes.API.Mediation;
using CulinaryRecipes.API.Services.Interfaces;
using CulinaryRecipes.API.UnitOfWork;
using RecipesModel = CulinaryRecipes.API.Models.Recipes;
using CulinaryRecipes.API.Models;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CulinaryRecipes.API.Features.Recipes.Handlers
{
    public class UpsertRecipeCommandHandler(IUnitOfWork unitOfWork, IPhotoService photoService) : IRequestHandler<UpsertRecipeCommand, UpsertRecipeResult>
    {
        private readonly IUnitOfWork _unitOfWork = unitOfWork;
        private readonly IPhotoService _photoService = photoService;

        public async Task<UpsertRecipeResult> Handle(UpsertRecipeCommand request, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(request.RecipeJson))
            {
                return UpsertRecipeResult.BadRequest();
            }

            RecipesModel? recipeModel;
            try
            {
                using var document = JsonDocument.Parse(request.RecipeJson);
                recipeModel = document.Deserialize<RecipesModel>();
                if (recipeModel == null)
                {
                    return UpsertRecipeResult.BadRequest();
                }

                var errors = ValidateRecipe(recipeModel, document.RootElement);
                if (errors.Count > 0)
                {
                    return UpsertRecipeResult.BadRequest(errors);
                }
            }
            catch (JsonException exception)
            {
                // Map deserialization failures inside list items to their parent field.
                return exception.Path?.Split('[', 2)[0] switch
                {
                    "$.servings" => UpsertRecipeResult.BadRequest("servings", "positiveInteger"),
                    "$.preparationTime" => UpsertRecipeResult.BadRequest("preparationTime", "nonNegativeInteger"),
                    "$.cookingTime" => UpsertRecipeResult.BadRequest("cookingTime", "nonNegativeInteger"),
                    "$.ingredients" => UpsertRecipeResult.BadRequest("ingredients"),
                    "$.instructions" => UpsertRecipeResult.BadRequest("instructions"),
                    "$.language" => UpsertRecipeResult.BadRequest("language"),
                    "$.translations" => UpsertRecipeResult.BadRequest("translations"),
                    _ => UpsertRecipeResult.BadRequest()
                };
            }

            var photoUploadResult = new ImageUploadResult();
            if (request.Photo != null)
            {
                photoUploadResult = await _photoService.UploadPhotoAsync(request.Photo);
            }

            if (!string.IsNullOrEmpty(recipeModel.id))
            {
                var recipeFromDb = await _unitOfWork.Recipes.GetByIdAsync(recipeModel.id);
                if (recipeFromDb == null)
                {
                    return UpsertRecipeResult.NotFound();
                }

                recipeModel.LikedByUsers = recipeFromDb.LikedByUsers;
                recipeModel.updatedAt = DateTime.UtcNow;

                if (recipeFromDb.createdBy == request.UserNick || request.IsAdmin)
                {
                    // A client that predates language selection can only edit the primary content.
                    if (recipeModel.language == null)
                    {
                        recipeModel.language = recipeFromDb.language;
                        recipeModel.translations = recipeFromDb.translations;
                    }

                    recipeModel.updatedBy = request.UserNick;
                    recipeModel.isActive = true;
                    if (photoUploadResult?.SecureUrl?.AbsoluteUri != null)
                    {
                        recipeModel.photo = BuildPhoto(photoUploadResult);
                    }

                    await _unitOfWork.Recipes.ReplaceAsync(recipeModel.id, recipeModel);
                    await _unitOfWork.SaveChangesAsync();
                    return UpsertRecipeResult.Updated();
                }

                return UpsertRecipeResult.Unauthorized();
            }

            recipeModel.createdAt = DateTime.UtcNow;
            recipeModel.createdBy = request.UserNick;
            recipeModel.isActive = true;

            if (photoUploadResult?.SecureUrl?.AbsoluteUri != null)
            {
                recipeModel.photo = BuildPhoto(photoUploadResult);
            }
            else
            {
                recipeModel.photo = new Photo
                {
                    url = string.Empty,
                    publicId = string.Empty,
                    mainColor = string.Empty
                };
            }

            await _unitOfWork.Recipes.InsertAsync(recipeModel);
            await _unitOfWork.SaveChangesAsync();
            return UpsertRecipeResult.Created(recipeModel);
        }

        private static Dictionary<string, string[]> ValidateRecipe(RecipesModel recipe, JsonElement source)
        {
            var errors = new Dictionary<string, string[]>();
            ValidateContent(recipe, errors);

            if (recipe.servings < 1)
                errors["servings"] = ["positiveInteger"];
            // Missing integer properties deserialize as zero, which is a valid duration.
            if (recipe.preparationTime < 0 || !source.TryGetProperty("preparationTime", out _))
                errors["preparationTime"] = ["nonNegativeInteger"];
            if (recipe.cookingTime < 0 || !source.TryGetProperty("cookingTime", out _))
                errors["cookingTime"] = ["nonNegativeInteger"];

            if (recipe.language == null && recipe.translations is { Count: > 0 })
                errors["language"] = ["required"];
            else if (recipe.language != null && !RecipeTranslation.IsSupportedLanguage(recipe.language))
                errors["language"] = ["invalid"];

            if (recipe.translations == null)
            {
                errors["translations"] = ["invalid"];
                return errors;
            }

            var languages = new HashSet<string?> { recipe.language };
            foreach (var translation in recipe.translations)
            {
                if (translation == null || !RecipeTranslation.IsSupportedLanguage(translation.language)
                    || !languages.Add(translation.language))
                {
                    errors["translations"] = ["invalid"];
                    continue;
                }

                ValidateContent(translation, errors, $"translations.{translation.language}.");
            }

            return errors;
        }

        private static void ValidateContent(RecipeTranslation recipe, Dictionary<string, string[]> errors, string prefix = "")
        {
            if (string.IsNullOrWhiteSpace(recipe.title))
                errors[prefix + "title"] = ["required"];
            if (string.IsNullOrWhiteSpace(recipe.description))
                errors[prefix + "description"] = ["required"];
            if (string.IsNullOrWhiteSpace(recipe.category))
                errors[prefix + "category"] = ["required"];

            if (recipe.ingredients is not { Count: > 0 })
                errors[prefix + "ingredients"] = ["required"];
            else if (recipe.ingredients.Any(item => string.IsNullOrWhiteSpace(item?.name)
                || string.IsNullOrWhiteSpace(item.quantity)))
                errors[prefix + "ingredients"] = ["invalid"];

            if (recipe.instructions is not { Count: > 0 })
                errors[prefix + "instructions"] = ["required"];
            else if (recipe.instructions.Any(string.IsNullOrWhiteSpace))
                errors[prefix + "instructions"] = ["invalid"];
        }

        private static Photo BuildPhoto(ImageUploadResult imageUploadResult)
        {
            return new Photo
            {
                url = imageUploadResult.SecureUrl.AbsoluteUri,
                publicId = imageUploadResult.PublicId,
                mainColor = imageUploadResult.Colors[0][0]
            };
        }
    }

    public class DeleteRecipeCommandHandler : IRequestHandler<DeleteRecipeCommand, bool>
    {
        private readonly IUnitOfWork _unitOfWork;

        public DeleteRecipeCommandHandler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<bool> Handle(DeleteRecipeCommand request, CancellationToken cancellationToken)
        {
            var recipe = await _unitOfWork.Recipes.GetByIdAsync(request.Id);
            if (recipe == null)
            {
                return false;
            }

            recipe.isActive = false;
            await _unitOfWork.Recipes.ReplaceAsync(request.Id, recipe);
            await _unitOfWork.SaveChangesAsync();
            return true;
        }
    }

    public class LikeRecipeToggleCommandHandler : IRequestHandler<LikeRecipeToggleCommand, bool>
    {
        private readonly IUnitOfWork _unitOfWork;

        public LikeRecipeToggleCommandHandler(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }

        public async Task<bool> Handle(LikeRecipeToggleCommand request, CancellationToken cancellationToken)
        {
            return await _unitOfWork.Recipes.LikeRecipeToggleAsync(request.RecipeId, request.UserId);
        }
    }
}
