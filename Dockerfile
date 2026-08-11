FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY ./rip.ge.Api/*.csproj ./rip.ge.Api/
COPY ./rip.ge.Domain/*.csproj ./rip.ge.Domain/
COPY ./rip.ge.Infrastructure/*.csproj ./rip.ge.Infrastructure/
COPY ./rip.ge.Errors/*.csproj ./rip.ge.Errors/
COPY ./rip.ge.Messaging.Contracts/*.csproj ./rip.ge.Messaging.Contracts/

RUN dotnet restore ./rip.ge.Api/

COPY . .

RUN dotnet publish ./rip.ge.Api/ -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["dotnet", "rip.ge.Api.dll"]
