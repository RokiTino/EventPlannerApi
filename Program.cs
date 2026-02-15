using EventPlannerApi.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add DbContext
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add services
builder.Services.AddOpenApi();
builder.Services.AddControllers();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

// Serve static files from wwwroot (swagger UI HTML)
app.UseStaticFiles();

// Redirect /swagger to the static swagger UI page
app.MapGet("/swagger", context =>
{
    context.Response.Redirect("/swagger-ui.html");
    return Task.CompletedTask;
});

app.MapControllers();

app.Run();