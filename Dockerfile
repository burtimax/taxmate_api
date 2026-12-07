FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY ["src/TaxMate.Api/TaxMate.Api.csproj", "src/TaxMate.Api/"]
COPY ["src/BuildingBlocks/TaxMate.Shared/TaxMate.Shared.csproj", "src/BuildingBlocks/TaxMate.Shared/"]
COPY ["src/BuildingBlocks/TaxMate.Core/TaxMate.Core.csproj", "src/BuildingBlocks/TaxMate.Core/"]
COPY ["src/BuildingBlocks/TaxMate.TaxKit/TaxMate.TaxKit.csproj", "src/BuildingBlocks/TaxMate.TaxKit/"]
COPY ["src/Modules/Platform/TaxMate.Modules.Platform/TaxMate.Modules.Platform.csproj", "src/Modules/Platform/TaxMate.Modules.Platform/"]
COPY ["src/Modules/UltimaBcs/TaxMate.Modules.UltimaBcs/TaxMate.Modules.UltimaBcs.csproj", "src/Modules/UltimaBcs/TaxMate.Modules.UltimaBcs/"]
RUN dotnet restore "src/TaxMate.Api/TaxMate.Api.csproj"
COPY . .
WORKDIR "/src/src/TaxMate.Api"
RUN dotnet build "TaxMate.Api.csproj" -c Release -o /app/build

FROM build AS publish
RUN dotnet publish "TaxMate.Api.csproj" -c Release -o /app/publish

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "TaxMate.Api.dll"]
