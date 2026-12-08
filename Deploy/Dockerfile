# syntax=docker/dockerfile:1

# --- Stage 1: сборка ---------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Сначала копируем только файлы проектов: слой restore переиспользуется до тех
# пор, пока не изменились csproj, поэтому повторные сборки не скачивают NuGet
# заново. Раньше `COPY ./ ./` + restore инвалидировали кэш на каждом коммите.
COPY KnowledgeApp/KnowledgeApp.API/KnowledgeApp.API.csproj KnowledgeApp/KnowledgeApp.API/
COPY KnowledgeApp/KnowledgeApp.Application/KnowledgeApp.Application.csproj KnowledgeApp/KnowledgeApp.Application/
COPY KnowledgeApp/KnowledgeApp.Domain/KnowledgeApp.Domain.csproj KnowledgeApp/KnowledgeApp.Domain/
COPY KnowledgeApp/KnowledgeApp.Infrastructure/KnowledgeApp.Infrastructure.csproj KnowledgeApp/KnowledgeApp.Infrastructure/
RUN dotnet restore "KnowledgeApp/KnowledgeApp.API/KnowledgeApp.API.csproj"

# Затем исходный код — этот слой меняется на каждый коммит.
COPY KnowledgeApp/ KnowledgeApp/

RUN dotnet publish "KnowledgeApp/KnowledgeApp.API/KnowledgeApp.API.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    -p:UseAppHost=false \
    -p:DebugType=none \
    -p:DebugSymbols=false

# --- Stage 2: runtime -------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime

# curl нужен healthcheck'у compose (`docker compose up --wait`).
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080 \
    DOTNET_RUNNING_IN_CONTAINER=true

EXPOSE 8080

ENTRYPOINT ["dotnet", "KnowledgeApp.API.dll"]
