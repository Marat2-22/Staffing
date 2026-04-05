using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using Staffing.Api.Startup;
using Staffing.Infrastructure;
using Staffing.Infrastructure.Excel;
using Staffing.Infrastructure.Forecasting;

var builder = WebApplication.CreateBuilder(args);

// Services
builder.Services.AddScoped<ExcelImportProcessor>();
builder.Services.AddScoped<ForecastService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Staffing API",
        Version = "v1"
    });

    c.MapType<DateOnly>(() => new OpenApiSchema
    {
        Type = "string",
        Format = "date",
        Example = new OpenApiString("2025-12-01")
    });

    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Введите: Bearer {ваш JWT токен}"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<DbSeederHostedService>();

var app = builder.Build();

// Swagger
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseDeveloperExceptionPage();
}

app.UseHttpsRedirection();

// ВАЖНО: включаем отдачу index.html и файлов из wwwroot
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthorization();

app.MapControllers();

// Если пользователь открыл не API-маршрут, а обычный URL — отдаём dashboard
app.MapFallbackToFile("index.html");

app.Run();