FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY CareerAI.csproj ./
RUN dotnet restore CareerAI.csproj --disable-parallel /p:NuGetAudit=false
COPY . ./
RUN dotnet publish CareerAI.csproj -c Release -o /app/publish --no-restore -m:1 /p:UseSharedCompilation=false /p:NuGetAudit=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080
ENTRYPOINT ["dotnet", "CareerAI.dll"]
