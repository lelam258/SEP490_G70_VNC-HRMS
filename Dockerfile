# Stage 1: Build React + Vite SPA
FROM node:20-alpine AS frontend-build
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# Stage 2: Publish ASP.NET Core 8 Backend
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS backend-build
WORKDIR /src/backend
COPY backend/Directory.Build.props backend/global.json backend/Backend.csproj ./
RUN dotnet restore Backend.csproj
COPY backend/ ./
RUN dotnet publish Backend.csproj -c Release -o /app/publish --no-restore

# Stage 3: Final Runtime Image (Backend + React SPA in wwwroot)
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Install fonts/fontconfig for QuestPDF Vietnamese text rendering on Linux
RUN apt-get update \
    && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core \
    && rm -rf /var/lib/apt/lists/*

COPY --from=backend-build /app/publish ./
COPY --from=frontend-build /src/frontend/dist ./wwwroot

ENV ASPNETCORE_ENVIRONMENT=Production
ENV PORT=10000
EXPOSE 10000

ENTRYPOINT ["sh", "-c", "exec dotnet Backend.dll --urls http://0.0.0.0:${PORT:-10000}"]
