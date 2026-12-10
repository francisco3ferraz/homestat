# Build context: the repository root.

FROM node:26-alpine AS dashboard
WORKDIR /src/dashboard
COPY dashboard/package.json dashboard/package-lock.json ./
RUN npm ci
COPY dashboard/ ./
COPY backend/src/Homestat.Api/openapi.json /src/backend/src/Homestat.Api/openapi.json
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS backend
WORKDIR /src
COPY contract/schemas/ contract/schemas/
COPY backend/ backend/
RUN dotnet publish backend/src/Homestat.Api -c Release -o /app -p:OpenApiGenerateDocuments=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=backend /app ./
COPY --from=dashboard /src/dashboard/dist ./wwwroot
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "Homestat.Api.dll"]
