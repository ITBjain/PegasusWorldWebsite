FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY PegasusPlusWorld/*.csproj ./PegasusPlusWorld/
RUN dotnet restore ./PegasusPlusWorld/PegasusPlusWorld.csproj

COPY PegasusPlusWorld/ ./PegasusPlusWorld/
RUN dotnet publish ./PegasusPlusWorld/PegasusPlusWorld.csproj -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app/publish .

EXPOSE 8080
ENTRYPOINT ["sh", "-c", "dotnet PegasusPlusWorld.dll --urls http://0.0.0.0:${PORT:-8080}"]