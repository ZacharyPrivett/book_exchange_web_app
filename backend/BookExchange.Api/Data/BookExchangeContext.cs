using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Users.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BookExchange.Api.Data;

public class BookExchangeContext : IdentityDbContext<ApplicationUser>
{
    public BookExchangeContext(DbContextOptions<BookExchangeContext> options)
        : base(options) {}

    // Book DbSets
    //public DbSet<Book> Books => Set<Book>();
    public DbSet<Genre> Genres => Set<Genre>();
    public DbSet<Condition> Condition => Set<Condition>();
    public DbSet<BookCatalog> BookCatalogs => Set<BookCatalog>();
    public DbSet<Author> Authors => Set<Author>();
    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<LibraryEntry> LibraryEntries => Set<LibraryEntry>();

    // Auth DbSets
    public DbSet<RefreshToken> RefreshToken => Set<RefreshToken>();
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {   
        // Configure Identity tables
        base.OnModelCreating(modelBuilder);

        // Book condition seed data
        modelBuilder.Entity<Condition>().HasData(
            new { Id = 1, Name = "New" },
            new { Id = 2, Name = "Like New" },
            new { Id = 3, Name = "Good" },
            new { Id = 4, Name = "Fair" },
            new { Id = 5, Name = "Worn" }
        );

        modelBuilder.Entity<BookCatalog>()
            .HasMany(b => b.Authors)
            .WithMany(a => a.Books)
            .UsingEntity(j => j.ToTable("BookCatalogAuthors"));

        modelBuilder.Entity<BookCatalog>()
            .HasMany(b => b.Genres)
            .WithMany(g => g.Books)
            .UsingEntity(j => j.ToTable("BookCatalogGenres"));

        modelBuilder.Entity<BookCatalog>()
            .HasIndex(b => b.GoogleBooksId)
            .IsUnique()
            .HasFilter("[GoogleBooksId] IS NOT NULL");

        // Configure UserProfile
        modelBuilder.Entity<UserProfile>(entity =>
        {
            entity.HasIndex(e => e.DisplayName).IsUnique();
            entity.HasOne(e => e.User)
                  .WithOne(u => u.Profile)
                  .HasForeignKey<UserProfile>(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure Review — one review per user per book
        modelBuilder.Entity<Review>(entity =>
        {
            entity.HasIndex(e => new { e.UserId, e.BookCatalogId }).IsUnique();
            entity.Property(e => e.Rating).HasColumnType("decimal(3,1)"); // 0.0–10.0, one decimal place
            entity.HasOne(e => e.User)
                  .WithMany(u => u.Reviews)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure LibraryEntry — one shelf entry per user per book
        modelBuilder.Entity<LibraryEntry>(entity =>
        {
            entity.HasIndex(e => new { e.UserId, e.BookCatalogId }).IsUnique();
            entity.HasOne(e => e.User)
                  .WithMany(u => u.LibraryEntries)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure RefreshToken
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasOne(e => e.User)
                  .WithMany(u => u.RefreshTokens)
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);    
        });

        // Identiy roles seed data
        var adminRoleId = "1";
        var userRoleId = "2";
        var moderatorRoleId = "3";

        modelBuilder.Entity<IdentityRole>().HasData(
            new IdentityRole
            { 
                Id = adminRoleId,
                Name = "Admin",
                NormalizedName = "ADMIN",
                ConcurrencyStamp = "admin-role-v1"
            },
            new IdentityRole
            {
                Id = userRoleId,
                Name = "User",
                NormalizedName = "USER",
                ConcurrencyStamp = "user-role-v1"
            },
            new IdentityRole
            {
                Id = moderatorRoleId,
                Name = "Moderator",
                NormalizedName = "MODERATOR",
                ConcurrencyStamp = "moderator-role-v1"
            }
        );
    }
}
