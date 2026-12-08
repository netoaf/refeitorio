using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using WebApplication1.Data;
using WebApplication1.DTOs;
using WebApplication1.Models;
using WebApplication1.Repositories;
using WebApplication1.Services;
using Xunit;

namespace WebApplication1.Tests;

public class AdminApiTests
{
    private static ApplicationDbContext Db()
    {
        var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        db.Categories.Add(new Category { Id = 1, Name = "Snacks" });
        db.SaveChanges();
        return db;
    }

    private static UserService Users(ApplicationDbContext db) => new(new UserRepository(db), new PasswordHasher<User>());
    private static ProductService Products(ApplicationDbContext db) => new(new ProductRepository(db, NullLogger<ProductRepository>.Instance));

    private static RegisterUserDTO NewUser(string number = "func1", string role = "Staff") =>
        new() { UserNumber = number, Password = "Teste-2026!", Name = "Teste", UserType = role };

    [Fact]
    public async Task Admin_CreatesAStaffAccount_ThatCanSignIn()
    {
        var db = Db(); var users = Users(db);

        var (user, error) = await users.CreateByAdminAsync(NewUser());

        Assert.Null(error);
        Assert.Equal("Staff", user.UserType);
        Assert.NotNull(await users.AuthenticateAsync(new LoginDTO { UserNumber = "func1", Password = "Teste-2026!" }));
    }

    [Theory]
    [InlineData("SuperAdmin")]
    [InlineData("staff")]
    [InlineData("")]
    public async Task Admin_CannotCreateAnUnknownRole(string role)
    {
        var (user, error) = await Users(Db()).CreateByAdminAsync(NewUser(role: role));

        Assert.Null(user);
        Assert.NotNull(error);
    }

    [Fact]
    public async Task Admin_CannotReuseAUserNumber()
    {
        var users = Users(Db());
        await users.CreateByAdminAsync(NewUser());

        var (user, error) = await users.CreateByAdminAsync(NewUser());

        Assert.Null(user);
        Assert.Contains("Já existe", error);
    }

    [Fact]
    public async Task CreatingAProduct_KeepsItsImageAndAvailability()
    {
        var db = Db();
        var created = await Products(db).CreateAsync(new CreateProductDTO
        {
            Name = "Iogurte", Description = "Natural", Price = 0.9m, CategoryId = 1, Stock = 10,
            ImageUrl = "/images/gelado.png", IsAvailable = false
        });

        var saved = db.Products.Find(created.Id);
        Assert.Equal("/images/gelado.png", saved.ImageUrl);
        Assert.False(saved.IsAvailable);
    }

    [Fact]
    public async Task UpdatingAProduct_WithoutImage_KeepsTheCurrentOne()
    {
        var db = Db(); var products = Products(db);
        var created = await products.CreateAsync(new CreateProductDTO { Name = "A", Description = "", Price = 1, CategoryId = 1, ImageUrl = "/images/maca.png" });

        await products.UpdateAsync(created.Id, new CreateProductDTO { Name = "B", Description = "", Price = 2, CategoryId = 1 });

        var saved = db.Products.Find(created.Id);
        Assert.Equal("B", saved.Name);
        Assert.Equal("/images/maca.png", saved.ImageUrl);
    }
}
