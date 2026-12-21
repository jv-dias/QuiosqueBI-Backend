using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using QuiosqueBI.API.Data;
using QuiosqueBI.API.Services;
using QuiosqueBI.API.Services.Analise;
using QuiosqueBI.API.Services.Analise.Coleta;
using QuiosqueBI.API.Services.Analise.Exploracao;
using QuiosqueBI.API.Services.Analise.Exploracao.Estatistica;
using QuiosqueBI.API.Services.Analise.Exploracao.Profiling;
using QuiosqueBI.API.Services.Analise.Persistencia;
using QuiosqueBI.API.Services.Analise.Preparacao;

try
{
    var builder = WebApplication.CreateBuilder(args);
    var env = builder.Environment;

    // --- SEÇÃO DE SERVIÇOS ---
    builder.Services.AddControllers();
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();

    builder.Services.AddScoped<IAuthService, AuthService>();
    builder.Services.AddScoped<IAnaliseOrquestradorService, AnaliseOrquestradorService>();
    builder.Services.AddScoped<IColetaService, ColetaService>();
    builder.Services.AddScoped<IPreparacaoService, PreparacaoService>();
    builder.Services.AddScoped<IProfilingService, ProfilingService>();
    builder.Services.AddScoped<IEstatisticaDescritivaService, EstatisticaDescritivaService>();
    builder.Services.AddScoped<IExploracaoService, ExploracaoService>();
    builder.Services.AddScoped<IPersistenciaService, PersistenciaService>();

    // Configuração de CORS orientada por ambiente e appsettings
    var origensConfiguradas = builder.Configuration
        .GetSection("Cors:AllowedOrigins")
        .Get<string[]>()?
        .Where(o => !string.IsNullOrWhiteSpace(o))
        .ToList() ?? new List<string>();

    if (env.IsDevelopment())
    {
        foreach (var origemDev in new[] { "http://localhost:5173", "http://127.0.0.1:5173" })
        {
            if (!origensConfiguradas.Contains(origemDev, StringComparer.OrdinalIgnoreCase))
            {
                origensConfiguradas.Add(origemDev);
            }
        }
    }

    var origensPermitidas = origensConfiguradas.ToArray();

    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            if (origensPermitidas.Length > 0)
            {
                policy.WithOrigins(origensPermitidas)
                      .AllowAnyMethod()
                      .AllowAnyHeader()
                      .WithExposedHeaders("Content-Disposition");
            }
        });
    });

    // Configuração do Entity Framework Core
    var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
    builder.Services.AddDbContext<ApplicationDbContext>(options =>
        options.UseNpgsql(connectionString));

    // Configuração do Identity (alinhada à política do frontend: mínimo 6 caracteres)
    builder.Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequireUppercase = false;
        options.Password.RequiredLength = 6;
        options.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+ áéíóúàâêôãõç";
        options.User.RequireUniqueEmail = true;
    })
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

    // Configuração do JWT Authentication
    var jwtSecret = builder.Configuration["Jwt:SecretKey"]
        ?? throw new InvalidOperationException("Chave Jwt:SecretKey não configurada.");

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.SaveToken = true;
        options.RequireHttpsMetadata = !env.IsDevelopment();
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.Zero,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });

    var app = builder.Build();

    var habilitarSwagger = env.IsDevelopment() ||
        builder.Configuration.GetValue<bool>("Swagger:Enabled");
    if (habilitarSwagger)
    {
        app.UseSwagger();
        app.UseSwaggerUI();
    }

    app.UseRouting();
    app.UseCors();

    app.Use(async (context, next) =>
    {
        await next();

        if (context.Response.StatusCode == 404 && !context.Response.HasStarted)
        {
            app.Logger.LogWarning("Rota não encontrada: {Method} {Path}", context.Request.Method, context.Request.Path);

            if (context.Request.Method == HttpMethods.Options)
            {
                context.Response.StatusCode = StatusCodes.Status200OK;
                context.Response.Headers["Access-Control-Allow-Methods"] = "GET, POST, PUT, DELETE, OPTIONS";
                context.Response.Headers["Access-Control-Allow-Headers"] = "Content-Type, Authorization";
            }
        }
    });

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapGet("/", () => "API QuiosqueBI funcionando!");
    app.MapGet("/health", () => Results.Ok("Healthy"));

    // Migração e criação inicial de roles
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        dbContext.Database.Migrate();

        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        string[] roleNames = { "Admin", "Testador", "Usuario" };
        foreach (var roleName in roleNames)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole(roleName));
            }
        }
    }

    app.Run();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Erro crítico na inicialização da API: {ex}");
    var fallbackBuilder = WebApplication.CreateBuilder(args);
    var fallbackApp = fallbackBuilder.Build();
    fallbackApp.MapGet("/", () => Results.Problem(
        detail: "Erro interno ao inicializar a aplicação. Consulte os logs do servidor.",
        title: "Erro Crítico na Inicialização da API",
        statusCode: StatusCodes.Status500InternalServerError
    ));
    fallbackApp.Run();
}
