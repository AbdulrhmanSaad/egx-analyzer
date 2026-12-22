FROM node:24-slim AS web
WORKDIR /src
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npx ng build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS api
WORKDIR /src
COPY backend/EgxAnalyzer.Api/EgxAnalyzer.Api.csproj ./
RUN dotnet restore
COPY backend/EgxAnalyzer.Api/ ./
RUN dotnet publish -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /out ./
COPY --from=web /src/dist/frontend/browser ./wwwroot
RUN mkdir data && chown app data
USER app
ENV PublicMode=true
EXPOSE 8080
VOLUME /app/data
ENTRYPOINT ["dotnet", "EgxAnalyzer.Api.dll"]
