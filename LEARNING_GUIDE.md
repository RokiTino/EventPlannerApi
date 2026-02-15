# Event Planner API - Learning Guide

This guide walks you through implementing the core backend features for your Event Planner application.

## Table of Contents
1. [User Entity](#user-entity)
2. [Database Setup (SQL Server + Entity Framework Core)](#database-setup)
3. [JWT Authentication](#jwt-authentication)
4. [Events Per User](#events-per-user)

---

## User Entity

### Step 1: Create the User Model

Create a new folder called `Models` and add a `User.cs` file.

**File:** `Models/User.cs`
```csharp
public class User
{
    public int Id { get; set; }
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!; // Never store plain passwords!
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    
    // Relationship: One user has many events
    public ICollection<Event>? Events { get; set; }
}
```

**Why each property?**
- `Id`: Primary key - uniquely identifies each user
- `Username`: User's login name
- `Email`: For notifications and account recovery
- `PasswordHash`: Secure way to store passwords (never store plain text!)
- `CreatedAt/UpdatedAt`: Audit trail
- `Events`: Navigation property for relationship (explained later)

---

## Database Setup

### Step 1: Install Required NuGet Packages

Add these to your `EventPlannerApi.csproj`:

```xml
<ItemGroup>
    <PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" Version="8.0.0" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Tools" Version="8.0.0" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="8.0.0" />
</ItemGroup>
```

**What each does:**
- `SqlServer`: Driver to connect to SQL Server database
- `Tools`: Enables `dotnet ef` commands for migrations
- `Design`: Required for EF Core to generate migrations

### Step 2: Create DbContext

Create `Data/AppDbContext.cs`:

```csharp
using Microsoft.EntityFrameworkCore;

namespace EventPlannerApi.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) 
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Event> Events => Set<Event>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // User configuration
        modelBuilder.Entity<User>()
            .HasKey(u => u.Id);
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Email)
            .IsUnique();
        modelBuilder.Entity<User>()
            .HasIndex(u => u.Username)
            .IsUnique();

        // Event configuration
        modelBuilder.Entity<Event>()
            .HasOne(e => e.User)
            .WithMany(u => u.Events)
            .HasForeignKey(e => e.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
```

**Key concepts:**
- `DbContext`: Represents your database
- `DbSet<T>`: Represents a table in the database
- `OnModelCreating`: Configure relationships and constraints
- Foreign key relationship: Event.UserId → User.Id (cascade delete)

### Step 3: Configure Connection String

Edit `appsettings.Development.json`:

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information"
    }
  },
  "ConnectionStrings": {
    "DefaultConnection": "Server=.;Database=EventPlannerDb;Trusted_Connection=true;Encrypt=false;"
  }
}
```

### Step 4: Register DbContext in Program.cs

Update your `Program.cs`:

```csharp
var builder = WebApplicationBuilder.CreateBuilder(args);

// Add DbContext
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// Add services
builder.Services.AddOpenApi();
builder.Services.AddControllers();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.MapControllers();
app.Run();
```

### Step 5: Create Database Migrations

Run these commands in terminal:

```bash
# Create initial migration
dotnet ef migrations add InitialCreate

# Apply migration to database
dotnet ef database update
```

This creates tables in your SQL Server database!

---

## JWT Authentication

### Step 1: Install JWT Package

Add to `EventPlannerApi.csproj`:

```xml
<ItemGroup>
    <PackageReference Include="System.IdentityModel.Tokens.Jwt" Version="7.0.0" />
    <PackageReference Include="Microsoft.IdentityModel.Tokens" Version="7.0.0" />
</ItemGroup>
```

### Step 2: Create Auth Models

Create `Models/AuthRequest.cs`:

```csharp
public class LoginRequest
{
    public string Username { get; set; } = null!;
    public string Password { get; set; } = null!;
}

public class LoginResponse
{
    public int UserId { get; set; }
    public string Username { get; set; } = null!;
    public string Token { get; set; } = null!;
}

public class RegisterRequest
{
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Password { get; set; } = null!;
}
```

### Step 3: Create Auth Service

Create `Services/AuthService.cs`:

```csharp
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace EventPlannerApi.Services;

public interface IAuthService
{
    Task<LoginResponse?> LoginAsync(LoginRequest request);
    Task<User?> RegisterAsync(RegisterRequest request);
}

public class AuthService : IAuthService
{
    private readonly AppDbContext _context;
    private readonly IConfiguration _configuration;

    public AuthService(AppDbContext context, IConfiguration configuration)
    {
        _context = context;
        _configuration = configuration;
    }

    // Hash password securely
    private string HashPassword(string password)
    {
        using (var sha256 = SHA256.Create())
        {
            var hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return Convert.ToBase64String(hash);
        }
    }

    // Verify password
    private bool VerifyPassword(string password, string hash)
    {
        var hashOfInput = HashPassword(password);
        return hashOfInput == hash;
    }

    // Generate JWT Token
    private string GenerateToken(User user)
    {
        var tokenHandler = new JwtSecurityTokenHandler();
        var key = Encoding.ASCII.GetBytes(_configuration["Jwt:Secret"] ?? "");

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Subject = new System.Security.Claims.ClaimsIdentity(new[]
            {
                new System.Security.Claims.Claim("sub", user.Id.ToString()),
                new System.Security.Claims.Claim("username", user.Username),
                new System.Security.Claims.Claim("email", user.Email)
            }),
            Expires = DateTime.UtcNow.AddDays(7),
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(key), 
                SecurityAlgorithms.HmacSha256Signature)
        };

        var token = tokenHandler.CreateToken(tokenDescriptor);
        return tokenHandler.WriteToken(token);
    }

    public async Task<LoginResponse?> LoginAsync(LoginRequest request)
    {
        var user = await _context.Users
            .FirstOrDefaultAsync(u => u.Username == request.Username);

        if (user == null || !VerifyPassword(request.Password, user.PasswordHash))
            return null; // Invalid credentials

        var token = GenerateToken(user);

        return new LoginResponse
        {
            UserId = user.Id,
            Username = user.Username,
            Token = token
        };
    }

    public async Task<User?> RegisterAsync(RegisterRequest request)
    {
        // Check if user exists
        if (await _context.Users.AnyAsync(u => u.Username == request.Username))
            return null;

        var user = new User
        {
            Username = request.Username,
            Email = request.Email,
            PasswordHash = HashPassword(request.Password),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.Users.Add(user);
        await _context.SaveChangesAsync();

        return user;
    }
}
```

### Step 4: Configure JWT in Program.cs

Update `Program.cs`:

```csharp
// Add JWT Authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.ASCII.GetBytes(builder.Configuration["Jwt:Secret"] ?? "")),
        ValidateIssuer = false,
        ValidateAudience = false
    };
});

// Register Auth Service
builder.Services.AddScoped<IAuthService, AuthService>();
```

### Step 5: Add JWT Secret to appsettings.Development.json

```json
{
  "Jwt": {
    "Secret": "your-very-long-secret-key-at-least-32-characters-long-use-something-random"
  }
}
```

### Step 6: Create Auth Controller

Create `Controllers/AuthController.cs`:

```csharp
using Microsoft.AspNetCore.Mvc;

namespace EventPlannerApi.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        var user = await _authService.RegisterAsync(request);
        if (user == null)
            return BadRequest("User already exists");

        return Ok(new { message = "Registration successful", userId = user.Id });
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var response = await _authService.LoginAsync(request);
        if (response == null)
            return Unauthorized("Invalid credentials");

        return Ok(response);
    }
}
```

---

## Events Per User

### Step 1: Create Event Entity

Create `Models/Event.cs`:

```csharp
public class Event
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public DateTime EventDate { get; set; }
    public string Location { get; set; } = null!;
    public int UserId { get; set; } // Foreign key
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    // Navigation property
    public User User { get; set; } = null!;
}
```

### Step 2: Create Event DTOs

Create `Models/EventDto.cs`:

```csharp
public class CreateEventRequest
{
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public DateTime EventDate { get; set; }
    public string Location { get; set; } = null!;
}

public class EventDto
{
    public int Id { get; set; }
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public DateTime EventDate { get; set; }
    public string Location { get; set; } = null!;
    public int UserId { get; set; }
    public DateTime CreatedAt { get; set; }
}
```

### Step 3: Create Event Service

Create `Services/EventService.cs`:

```csharp
namespace EventPlannerApi.Services;

public interface IEventService
{
    Task<EventDto?> CreateEventAsync(int userId, CreateEventRequest request);
    Task<IEnumerable<EventDto>> GetUserEventsAsync(int userId);
    Task<EventDto?> GetEventAsync(int eventId, int userId);
    Task<bool> UpdateEventAsync(int eventId, int userId, CreateEventRequest request);
    Task<bool> DeleteEventAsync(int eventId, int userId);
}

public class EventService : IEventService
{
    private readonly AppDbContext _context;

    public EventService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<EventDto?> CreateEventAsync(int userId, CreateEventRequest request)
    {
        var @event = new Event
        {
            Title = request.Title,
            Description = request.Description,
            EventDate = request.EventDate,
            Location = request.Location,
            UserId = userId,
            CreatedAt = DateTime.UtcNow
        };

        _context.Events.Add(@event);
        await _context.SaveChangesAsync();

        return MapToDto(@event);
    }

    public async Task<IEnumerable<EventDto>> GetUserEventsAsync(int userId)
    {
        var events = await _context.Events
            .Where(e => e.UserId == userId)
            .OrderBy(e => e.EventDate)
            .ToListAsync();

        return events.Select(MapToDto);
    }

    public async Task<EventDto?> GetEventAsync(int eventId, int userId)
    {
        var @event = await _context.Events
            .FirstOrDefaultAsync(e => e.Id == eventId && e.UserId == userId);

        return @event != null ? MapToDto(@event) : null;
    }

    public async Task<bool> UpdateEventAsync(int eventId, int userId, CreateEventRequest request)
    {
        var @event = await _context.Events
            .FirstOrDefaultAsync(e => e.Id == eventId && e.UserId == userId);

        if (@event == null)
            return false;

        @event.Title = request.Title;
        @event.Description = request.Description;
        @event.EventDate = request.EventDate;
        @event.Location = request.Location;

        await _context.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteEventAsync(int eventId, int userId)
    {
        var @event = await _context.Events
            .FirstOrDefaultAsync(e => e.Id == eventId && e.UserId == userId);

        if (@event == null)
            return false;

        _context.Events.Remove(@event);
        await _context.SaveChangesAsync();
        return true;
    }

    private EventDto MapToDto(Event @event)
    {
        return new EventDto
        {
            Id = @event.Id,
            Title = @event.Title,
            Description = @event.Description,
            EventDate = @event.EventDate,
            Location = @event.Location,
            UserId = @event.UserId,
            CreatedAt = @event.CreatedAt
        };
    }
}
```

### Step 4: Create Events Controller

Create `Controllers/EventsController.cs`:

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EventPlannerApi.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize] // Requires JWT token
public class EventsController : ControllerBase
{
    private readonly IEventService _eventService;

    public EventsController(IEventService eventService)
    {
        _eventService = eventService;
    }

    // Helper to get current user ID from JWT token
    private int GetUserId()
    {
        var userIdClaim = User.FindFirst("sub")?.Value;
        return int.Parse(userIdClaim ?? "0");
    }

    [HttpPost]
    public async Task<IActionResult> CreateEvent([FromBody] CreateEventRequest request)
    {
        var userId = GetUserId();
        var @event = await _eventService.CreateEventAsync(userId, request);
        return CreatedAtAction(nameof(GetEvent), new { id = @event.Id }, @event);
    }

    [HttpGet]
    public async Task<IActionResult> GetUserEvents()
    {
        var userId = GetUserId();
        var events = await _eventService.GetUserEventsAsync(userId);
        return Ok(events);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetEvent(int id)
    {
        var userId = GetUserId();
        var @event = await _eventService.GetEventAsync(id, userId);
        
        if (@event == null)
            return NotFound();

        return Ok(@event);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> UpdateEvent(int id, [FromBody] CreateEventRequest request)
    {
        var userId = GetUserId();
        var success = await _eventService.UpdateEventAsync(id, userId, request);

        if (!success)
            return NotFound();

        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteEvent(int id)
    {
        var userId = GetUserId();
        var success = await _eventService.DeleteEventAsync(id, userId);

        if (!success)
            return NotFound();

        return NoContent();
    }
}
```

### Step 5: Update Program.cs to Register Service

```csharp
builder.Services.AddScoped<IEventService, EventService>();
```

---

## Implementation Checklist

- [ ] Create `Models` folder with `User.cs`, `Event.cs`, auth models
- [ ] Create `Data` folder with `AppDbContext.cs`
- [ ] Update `.csproj` with required NuGet packages
- [ ] Update `Program.cs` with DbContext, Authentication, Services
- [ ] Add connection string and JWT secret to `appsettings.Development.json`
- [ ] Run `dotnet ef migrations add InitialCreate`
- [ ] Run `dotnet ef database update`
- [ ] Create `Services` folder with `AuthService.cs`, `EventService.cs`
- [ ] Create `Controllers` folder with `AuthController.cs`, `EventsController.cs`
- [ ] Test endpoints using REST client or Postman

---

## Testing Your API

### Register User
```
POST /api/auth/register
Content-Type: application/json

{
  "username": "john",
  "email": "john@example.com",
  "password": "password123"
}
```

### Login
```
POST /api/auth/login
Content-Type: application/json

{
  "username": "john",
  "password": "password123"
}
```

Response contains a token - copy it!

### Create Event
```
POST /api/events
Authorization: Bearer {your_token_here}
Content-Type: application/json

{
  "title": "Team Meeting",
  "description": "Quarterly sync",
  "eventDate": "2026-03-15T10:00:00",
  "location": "Conference Room A"
}
```

### Get All User Events
```
GET /api/events
Authorization: Bearer {your_token_here}
```

---

## Key Learning Points

1. **Models**: Define your database schema
2. **DbContext**: Bridge between code and database
3. **Migrations**: Version control for database changes
4. **Authentication**: Secure user credentials with hashing
5. **JWT**: Stateless authentication tokens
6. **Services**: Business logic layer
7. **Controllers**: HTTP endpoints
8. **Relationships**: Connect entities (User → Events)

Good luck with your implementation! 🚀
