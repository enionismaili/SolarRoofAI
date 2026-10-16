# syntax=docker/dockerfile:1

# ---------- build ----------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Kopjo veq project files-at fillimisht: ky layer i restore-it ruhet ne cache
# derisa te ndryshojne dependencies, jo sa here qe preket nje .cs.
COPY SolarRoofAI.sln .
COPY SolarRoofAI.Api/SolarRoofAI.Api.csproj SolarRoofAI.Api/
COPY SolarRoofAI.Application/SolarRoofAI.Application.csproj SolarRoofAI.Application/
COPY SolarRoofAI.Domain/SolarRoofAI.Domain.csproj SolarRoofAI.Domain/
COPY SolarRoofAI.Infrastructure/SolarRoofAI.Infrastructure.csproj SolarRoofAI.Infrastructure/
RUN dotnet restore SolarRoofAI.Api/SolarRoofAI.Api.csproj

COPY . .
RUN dotnet publish SolarRoofAI.Api/SolarRoofAI.Api.csproj \
    -c Release \
    -o /app \
    --no-restore

# ---------- runtime ----------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

COPY --from=build /app .

# Fallback-u lokal i imagery-t shkruan ketu kur R2 s'osht konfiguruar.
# Duhet me ekzistu dhe me kon i shkruajtshem para se me kalu te useri jo-root.
RUN mkdir -p /app/Storage && chown -R app:app /app/Storage

# Imazhet aspnet vijne me nje user jo-root te gatshem.
USER app

# Kestrel degjon veq HTTP; TLS mbaron te proxy-ja perpara.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "SolarRoofAI.Api.dll"]
