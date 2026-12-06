FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
EXPOSE 8080

ENV ASPNETCORE_URLS=http://+:8080

USER app
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG configuration=Release
WORKDIR /src
COPY ["backend/BookExchange.Api/BookExchange.Api.csproj", "backend/BookExchange.Api/"]
RUN dotnet restore "backend/BookExchange.Api/BookExchange.Api.csproj"
COPY . .
WORKDIR "/src/backend/BookExchange.Api"
RUN dotnet build "BookExchange.Api.csproj" -c $configuration -o /app/build

FROM build AS publish
ARG configuration=Release
RUN dotnet publish "BookExchange.Api.csproj" -c $configuration -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "BookExchange.Api.dll"]
