using CulinaryRecipes.API.Data.Interfaces;
using CulinaryRecipes.API.Extensions;
using CulinaryRecipes.API.Hubs;
using CulinaryRecipes.API.Models;
using CulinaryRecipes.API.Models.Identity;
using CulinaryRecipes.API.Models.Messaging;
using CulinaryRecipes.API.Models.Finance;
using Microsoft.OpenApi.Models;
using MongoDB.Bson.Serialization;
using MongoDB.Bson.Serialization.Serializers;

const string CorsPolicyName = "_myAllowSpecificOrigins";

var builder = WebApplication.CreateBuilder(args);

BsonSerializer.RegisterSerializer(new GuidSerializer(MongoDB.Bson.BsonType.String));
BsonSerializer.RegisterSerializer(new DateTimeSerializer(MongoDB.Bson.BsonType.String));
BsonSerializer.RegisterSerializer(new DateTimeOffsetSerializer(MongoDB.Bson.BsonType.String));

// Add services to the container.

builder.Services.AddCors(options =>
{
    options.AddPolicy(CorsPolicyName, policy =>
    {
        var allowedOrigins = new List<string>
        {
            "https://netreci.com",
            "https://www.netreci.com"
        };
        if (builder.Environment.IsDevelopment())
        {
            allowedOrigins.Add("http://localhost:4200");
        }

        policy.WithOrigins(allowedOrigins.ToArray())
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});


builder.Services.Configure<CulinaryRecipesDatabaseSettings>(
    builder.Configuration.GetSection("CulinaryRecipesDatabase"));

builder.Services.Configure<IdentityDatabaseSettings>(
    builder.Configuration.GetSection("IdentityDatabase"));

builder.Services.Configure<MessagingDatabaseSettings>(
    builder.Configuration.GetSection("MessagingDatabase"));

builder.Services.Configure<FinanceDatabaseSettings>(
    builder.Configuration.GetSection("FinanceDatabase"));

builder.Services.Configure<EmailSettings>(
    builder.Configuration.GetSection("SMTP"));

builder.Services.AddApplicationServices(builder.Configuration);

builder.Services.AddControllers();
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c => {
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo { Title = "CulinaryRecipesAPI", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme()
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "JWT Authorization header using the Bearer scheme. \r\n\r\n Enter 'Bearer' [space] and then your token in the text input below.\r\n\r\nExample: \"Bearer 1safsfsdfdfd\"",
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement {
        {
            new OpenApiSecurityScheme {
                Reference = new OpenApiReference {
                    Type = ReferenceType.SecurityScheme,
                        Id = "Bearer"
                }
            },
            new string[] {}
        }
    });
}) ;
builder.Services.AddApplicationIdentityServices(builder.Configuration);

var app = builder.Build();

SeedDatabase();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseCors(CorsPolicyName);

app.UseAuthentication();

app.UseAuthorization();

app.MapControllers();
app.MapHub<MessagingHub>("/hubs/messaging").RequireCors(CorsPolicyName);

app.Run();

void SeedDatabase() //can be placed at the very bottom under app.Run()
{
    using (var scope = app.Services.CreateScope())
    {
        var dbInitializer = scope.ServiceProvider.GetRequiredService<IDataSeeder>();
        dbInitializer.SeedRolesAsync().Wait();
        dbInitializer.SeedAdminUserAsync().Wait();
    }
}
