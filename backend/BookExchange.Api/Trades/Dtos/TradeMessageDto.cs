namespace BookExchange.Api.Trades.Dtos;

public record class TradeMessageDto(
    int Id,
    int TradeId,
    string SenderId,
    string SenderName,
    string Body,
    DateTime SentAt
);
