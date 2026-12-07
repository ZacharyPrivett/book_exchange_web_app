using System.ComponentModel.DataAnnotations;
using BookExchange.Api.Books.Entities;

namespace BookExchange.Api.Books.Dtos;

public record class AddToLibraryDto(
    [Required] ShelfStatus Status
);
