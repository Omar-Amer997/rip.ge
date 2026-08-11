FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY ./rip.ge.Messaging.Worker/*.csproj ./rip.ge.Messaging.Worker/
COPY ./rip.ge.Messaging.Contracts/*.csproj ./rip.ge.Messaging.Contracts/
COPY ./rip.ge.Infrastructure/*.csproj ./rip.ge.Infrastructure/
COPY ./rip.ge.Domain/*.csproj ./rip.ge.Domain/
COPY ./rip.ge.Errors/*.csproj ./rip.ge.Errors/

RUN dotnet restore ./rip.ge.Messaging.Worker/

COPY . .

RUN dotnet publish ./rip.ge.Messaging.Worker/ -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["dotnet", "rip.ge.Messaging.Worker.dll"]
