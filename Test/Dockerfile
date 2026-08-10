FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY ./Test.Api/*.csproj ./Test.Api/
COPY ./Test.Domain/*.csproj ./Test.Domain/
COPY ./Test.Infrastructure/*.csproj ./Test.Infrastructure/
COPY ./Test.Errors/*.csproj ./Test.Errors/

RUN dotnet restore ./Test.Api/

COPY . .

RUN dotnet publish ./Test.Api/ -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["dotnet", "Test.Api.dll"]
