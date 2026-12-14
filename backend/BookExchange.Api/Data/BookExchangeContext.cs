using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Books.Entities;
using BookExchange.Api.Legal.Entities;
using BookExchange.Api.Messages.Entities;
using BookExchange.Api.Trades.Entities;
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
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<UserPrivacySettings> UserPrivacySettings => Set<UserPrivacySettings>();
    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<UserFollow> UserFollows => Set<UserFollow>();
    public DbSet<DirectMessage> DirectMessages => Set<DirectMessage>();

    // Legal DbSets
    public DbSet<UserLegalAcceptance> UserLegalAcceptances => Set<UserLegalAcceptance>();

    // Trade DbSets
    public DbSet<Trade> Trades => Set<Trade>();
    public DbSet<TradeItem> TradeItems => Set<TradeItem>();
    public DbSet<TradeMessage> TradeMessages => Set<TradeMessage>();
    public DbSet<TradeReport> TradeReports => Set<TradeReport>();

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

        // Configure UserBlock — one row per blocker/blocked pair. Restrict on both sides avoids
        // SQL Server multiple-cascade-path errors.
        modelBuilder.Entity<UserBlock>(entity =>
        {
            entity.HasKey(e => new { e.BlockerId, e.BlockedId });
            entity.HasOne(e => e.Blocker)
                  .WithMany()
                  .HasForeignKey(e => e.BlockerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Blocked)
                  .WithMany()
                  .HasForeignKey(e => e.BlockedId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Friend requests — one pending request per requester/recipient pair.
        modelBuilder.Entity<FriendRequest>(entity =>
        {
            entity.HasIndex(e => new { e.RequesterId, e.RecipientId }).IsUnique();
            entity.HasOne(e => e.Requester)
                  .WithMany()
                  .HasForeignKey(e => e.RequesterId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Recipient)
                  .WithMany()
                  .HasForeignKey(e => e.RecipientId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Friendships — both directions are stored, so each friendship is two rows.
        modelBuilder.Entity<Friendship>(entity =>
        {
            entity.HasKey(e => new { e.UserId, e.FriendId });
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Friend)
                  .WithMany()
                  .HasForeignKey(e => e.FriendId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Follows — one row per follower/followee pair.
        modelBuilder.Entity<UserFollow>(entity =>
        {
            entity.HasKey(e => new { e.FollowerId, e.FolloweeId });
            entity.HasOne(e => e.Follower)
                  .WithMany()
                  .HasForeignKey(e => e.FollowerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Followee)
                  .WithMany()
                  .HasForeignKey(e => e.FolloweeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Direct messages — both user foreign keys are Restrict, like the other social tables.
        modelBuilder.Entity<DirectMessage>(entity =>
        {
            entity.Property(e => e.Body).HasMaxLength(2000);
            entity.HasIndex(e => new { e.SenderId, e.RecipientId, e.CreatedAt });
            entity.HasOne(e => e.Sender)
                  .WithMany()
                  .HasForeignKey(e => e.SenderId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Recipient)
                  .WithMany()
                  .HasForeignKey(e => e.RecipientId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        // Configure UserPrivacySettings — one row per user, removed along with the user.
        modelBuilder.Entity<UserPrivacySettings>(entity =>
        {
            entity.HasKey(e => e.UserId);
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // Configure UserLegalAcceptance — an append-only consent record, so deleting a user is blocked while rows exist.
        modelBuilder.Entity<UserLegalAcceptance>(entity =>
        {
            entity.Property(e => e.Version).HasMaxLength(20);
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.UserId, e.DocumentType, e.AcceptedAt });
        });

        // Configure trades. User foreign keys are Restrict (SQL Server would otherwise reject
        // the multiple cascade paths); trade children cascade with their parent trade.
        modelBuilder.Entity<Trade>(entity =>
        {
            entity.Property(e => e.RequesterSafetyVersion).HasMaxLength(20);
            entity.Property(e => e.OwnerSafetyVersion).HasMaxLength(20);
            entity.HasOne(e => e.Requester)
                  .WithMany()
                  .HasForeignKey(e => e.RequesterId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Owner)
                  .WithMany()
                  .HasForeignKey(e => e.OwnerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.RequesterId);
            entity.HasIndex(e => e.OwnerId);
        });

        modelBuilder.Entity<TradeItem>(entity =>
        {
            entity.HasOne(e => e.Trade)
                  .WithMany(t => t.Items)
                  .HasForeignKey(e => e.TradeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Listing)
                  .WithMany()
                  .HasForeignKey(e => e.ListingId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TradeId, e.ListingId }).IsUnique();
        });

        modelBuilder.Entity<TradeMessage>(entity =>
        {
            entity.HasOne(e => e.Trade)
                  .WithMany(t => t.Messages)
                  .HasForeignKey(e => e.TradeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Sender)
                  .WithMany()
                  .HasForeignKey(e => e.SenderId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => new { e.TradeId, e.SentAt });
        });

        modelBuilder.Entity<TradeReport>(entity =>
        {
            entity.HasOne(e => e.Trade)
                  .WithMany()
                  .HasForeignKey(e => e.TradeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Reporter)
                  .WithMany()
                  .HasForeignKey(e => e.ReporterId)
                  .OnDelete(DeleteBehavior.Restrict);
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
