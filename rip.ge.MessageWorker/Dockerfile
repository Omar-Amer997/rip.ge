FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src

COPY ./rip.ge.Messaging/*.csproj ./rip.ge.Messaging/
COPY ./rip.ge.MessageWorker/*.csproj ./rip.ge.MessageWorker/

RUN dotnet restore ./rip.ge.MessageWorker/

COPY . .

RUN dotnet publish ./rip.ge.MessageWorker/ -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:9.0

WORKDIR /app

COPY --from=build /app/publish .

EXPOSE 80
ENTRYPOINT ["dotnet", "rip.ge.MessageWorker.dll"]
