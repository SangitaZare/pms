FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json ./
COPY src/Pms.Domain/Pms.Domain.csproj src/Pms.Domain/
COPY src/Pms.Application/Pms.Application.csproj src/Pms.Application/
COPY src/Pms.Infrastructure/Pms.Infrastructure.csproj src/Pms.Infrastructure/
COPY src/Pms.Api/Pms.Api.csproj src/Pms.Api/
RUN dotnet restore src/Pms.Api/Pms.Api.csproj
COPY src/ src/
RUN dotnet publish src/Pms.Api/Pms.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Pms.Api.dll"]
