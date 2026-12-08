# MiniAccounting — phần mềm kế toán kép (.NET 8, EF/SQLite/PostgreSQL). Build-from-source cho cloud 24/7.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY *.csproj ./
COPY Platform/VinaCore.Core/VinaCore.Core.csproj ./Platform/VinaCore.Core/
RUN dotnet restore
COPY . .
RUN dotnet publish MiniAccounting.csproj -c Release -o /app/publish -p:UseAppHost=false -p:LangVersion=12.0

FROM mcr.microsoft.com/dotnet/aspnet:8.0
RUN apt-get update && apt-get install -y --no-install-recommends libfontconfig1 fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY --from=build /app/publish ./
# Tối ưu cho Render Free 512MB RAM & inotify thấp
ENV DOTNET_PROCESSOR_COUNT=1 \
    DOTNET_GCServer=0 \
    DOTNET_GCHeapHardLimit=0x10000000 \
    DOTNET_TieredPGO=0 \
    DOTNET_hostBuilder__reloadConfigOnChange=false
EXPOSE 8080
ENTRYPOINT ["dotnet", "MiniAccounting.dll"]
