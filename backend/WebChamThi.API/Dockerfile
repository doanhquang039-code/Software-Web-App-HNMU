# Stage 1: Build React Frontend
FROM node:20-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# Stage 2: Build & Publish .NET 9 API
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS backend-build
WORKDIR /src
COPY backend/WebChamThi.API/WebChamThi.API.csproj backend/WebChamThi.API/
RUN dotnet restore backend/WebChamThi.API/WebChamThi.API.csproj
COPY backend/WebChamThi.API/ backend/WebChamThi.API/
COPY --from=frontend-build /src/backend/WebChamThi.API/wwwroot backend/WebChamThi.API/wwwroot
RUN dotnet publish backend/WebChamThi.API/WebChamThi.API.csproj -c Release -o /app/publish

# Stage 3: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
# Cài Docker CLI để Backend gọi được Docker Engine trên host qua socket + curl cho healthcheck
RUN apt-get update && apt-get install -y docker.io curl && rm -rf /var/lib/apt/lists/*
COPY --from=backend-build /app/publish .
EXPOSE 5050
ENV ASPNETCORE_URLS=http://+:5050
ENTRYPOINT ["dotnet", "WebChamThi.API.dll"]

