FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build

WORKDIR /src
COPY rip.ge.MessageProcessor/rip.ge.MessageProcessor.csproj rip.ge.MessageProcessor/
COPY rip.ge.Messaging/rip.ge.Messaging.csproj rip.ge.Messaging/
RUN dotnet restore rip.ge.MessageProcessor/rip.ge.MessageProcessor.csproj
COPY . .
RUN dotnet publish rip.ge.MessageProcessor/rip.ge.MessageProcessor.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/runtime:9.0
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "rip.ge.MessageProcessor.dll"]
