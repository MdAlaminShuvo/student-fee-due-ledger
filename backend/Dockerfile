FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY StudentFeeLedger.sln ./
COPY src/StudentFeeLedger.Api/StudentFeeLedger.Api.csproj src/StudentFeeLedger.Api/
COPY tests/StudentFeeLedger.Tests/StudentFeeLedger.Tests.csproj tests/StudentFeeLedger.Tests/
RUN dotnet restore src/StudentFeeLedger.Api/StudentFeeLedger.Api.csproj

COPY . .
RUN dotnet publish src/StudentFeeLedger.Api/StudentFeeLedger.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "StudentFeeLedger.Api.dll"]
