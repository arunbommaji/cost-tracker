FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY CostTracker.sln ./
COPY src/CostTracker.Domain/CostTracker.Domain.csproj src/CostTracker.Domain/
COPY src/CostTracker.Api/CostTracker.Api.csproj src/CostTracker.Api/
COPY tests/CostTracker.Tests/CostTracker.Tests.csproj tests/CostTracker.Tests/
RUN dotnet restore
COPY . .
RUN dotnet publish src/CostTracker.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "CostTracker.Api.dll"]
