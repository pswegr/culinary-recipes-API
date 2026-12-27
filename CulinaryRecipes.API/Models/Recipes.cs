using MongoDB.Bson.Serialization.Attributes;

using CulinaryRecipes.API.Models.Interfaces;

namespace CulinaryRecipes.API.Models
{
    public class Recipes : RecipeTranslation, IEntity
    {
        [BsonId]
        [BsonRepresentation(MongoDB.Bson.BsonType.ObjectId)]
        public string? id { get; set; }
        public List<RecipeTranslation> translations { get; set; } = new();
        public int preparationTime { get; set; }
        public int cookingTime { get; set; }
        public int servings { get; set; }
        public string imageUrl { get; set; } = string.Empty;
        public string? createdBy { get; set; } = string.Empty;
        public string? updatedBy { get; set; } = string.Empty;
        public DateTime? createdAt { get; set; }
        public DateTime? updatedAt { get; set; }
        public Photo? photo { get; set; }
        public bool published { get; set; }
        public bool isActive {  get; set; }
        public List<string> LikedByUsers { get; set; } = new List<string>();
    }
}
