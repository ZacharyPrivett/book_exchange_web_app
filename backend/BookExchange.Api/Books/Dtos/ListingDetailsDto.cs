namespace BookExchange.Api.Books.Dtos;

public record class ListingDetailsDto(
    int Id,
    int CatalogId,
    string Title,
    List<string> Authors,
    List<string> Genres,
    string? Publisher,
    int? PublishedYear,
    int? PageCount,
    string? CoverImageUrl,
    string? Description,
    string ConditionName,
    string Status,
    string? Notes,
    string OwnerId,
    string OwnerDisplayName,
    DateTime CreatedAt,
    bool IsOwner
);
