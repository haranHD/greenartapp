# Stage 1: Build .NET 8 API
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project file and restore dependencies
COPY ["backend/Greenart.Api/Greenart.Api.csproj", "backend/Greenart.Api/"]

RUN dotnet restore "backend/Greenart.Api/Greenart.Api.csproj"

# Copy the API source and shared build settings.
COPY Directory.Build.targets ./
COPY backend/Greenart.Api/ backend/Greenart.Api/
WORKDIR "/src/backend/Greenart.Api"
RUN dotnet publish "Greenart.Api.csproj" -c Release -o /app/publish /p:UseAppHost=false

# Stage 2: Runtime image
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

# Render dynamically sets PORT environment variable (default 10000 or 5039)
ENV ASPNETCORE_HTTP_PORTS=5039
EXPOSE 5039

ENTRYPOINT ["dotnet", "Greenart.Api.dll"]

