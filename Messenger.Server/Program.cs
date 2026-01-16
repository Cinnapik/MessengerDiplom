using System.Text;
using Messenger.Data;
using Messenger.Data.Repositories;
using Messenger.Server.Hubs;
using Messenger.Server.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Настройка логирования
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .WriteTo.File("logs/messenger-.log", rollingInterval: RollingInterval.Day)
    .CreateLogger();

builder.Host.UseSerilog();

// Добавляем сервисы в контейнер
builder.Services.AddGrpc(options =>
{
    options.EnableDetailedErrors = true;
    options.MaxReceiveMessageSize = 2 * 1024 * 1024;
    options.MaxSendMessageSize = 5 * 1024 * 1024;
});

builder.Services.AddSignalR();

// Настройка Entity Framework
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Регистрация репозиториев
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IChatRepository, ChatRepository>();
builder.Services.AddScoped<IMessageRepository, MessageRepository>();

// Настройка аутентификации JWT
var jwtSettings = builder.Configuration.GetSection("JwtSettings");
var secretKey = jwtSettings["SecretKey"] ?? "YourSuperSecretKeyHereWithAtLeast32CharactersLong";
var issuer = jwtSettings["Issuer"] ?? "MessengerServer";
var audience = jwtSettings["Audience"] ?? "MessengerClient";

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = issuer,
        ValidAudience = audience,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey)),
        ClockSkew = TimeSpan.Zero
    };

    // Для SignalR
    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/chatHub"))
            {
                context.Token = accessToken;
            }
            
            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

// Настройка CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyMethod()
              .AllowAnyHeader();
    });
});

// Регистрация SignalR Hub
builder.Services.AddScoped<ChatHub>();

var app = builder.Build();

// Настройка конвейера HTTP запросов
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}

app.UseSerilogRequestLogging();
app.UseRouting();
app.UseCors("AllowAll");
app.UseAuthentication();
app.UseAuthorization();

// Настройка конечных точек
app.MapGrpcService<AuthService>();
app.MapGrpcService<ChatService>();
app.MapGrpcService<UserService>();

app.MapHub<ChatHub>("/chatHub");

app.MapGet("/", () => "Communication with gRPC endpoints must be made through a gRPC client. To learn how to create a client, visit: https://go.microsoft.com/fwlink/?linkid=2086909");

// Миграция базы данных и добавление seed данных
using (var scope = app.Services.CreateScope())
{
    try
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        dbContext.Database.Migrate();
        
        // Инициализация seed данных
        await InitializeDatabase(dbContext);
        Log.Information("Database migrated and seeded successfully");
    }
    catch (Exception ex)
    {
        Log.Error(ex, "An error occurred while migrating or seeding the database");
    }
}

// Запуск приложения
app.Run();

async Task InitializeDatabase(ApplicationDbContext context)
{
    if (await context.Users.AnyAsync())
    {
        return;
    }

    var users = new List<Messenger.Core.Models.User>();
    for (int i = 1; i <= 5; i++)
    {
        var user = new Messenger.Core.Models.User
        {
            Id = Guid.NewGuid(),
            Username = $"user{i}",
            Email = $"user{i}@company.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword($"Password{i}!"),
            FirstName = $"FirstName{i}",
            LastName = $"LastName{i}",
            Department = i % 2 == 0 ? "IT" : "HR",
            Position = i % 2 == 0 ? "Developer" : "Manager",
            Status = Messenger.Core.Models.UserStatus.Online,
            CreatedAt = DateTime.UtcNow,
            LastSeen = DateTime.UtcNow
        };
        users.Add(user);
    }

    var admin = new Messenger.Core.Models.User
    {
        Id = Guid.NewGuid(),
        Username = "admin",
        Email = "admin@company.com",
        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
        FirstName = "Admin",
        LastName = "System",
        Department = "IT",
        Position = "System Administrator",
        Status = Messenger.Core.Models.UserStatus.Online,
        CreatedAt = DateTime.UtcNow,
        LastSeen = DateTime.UtcNow
    };
    users.Add(admin);

    await context.Users.AddRangeAsync(users);
    await context.SaveChangesAsync();
}