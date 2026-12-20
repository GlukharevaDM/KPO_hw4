FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Shared/Shared.csproj Shared/
COPY Orders/Orders.csproj Orders/

RUN dotnet restore Orders/Orders.csproj

COPY Shared/ Shared/
COPY Orders/ Orders/

RUN dotnet publish Orders/Orders.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update && apt-get install -y --no-install-recommends curl && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

USER app

ENTRYPOINT ["dotnet", "Orders.dll"]
