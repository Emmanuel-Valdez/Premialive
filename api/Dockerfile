FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY LiveContest.sln ./
COPY LiveContest.Api/LiveContest.Api.csproj LiveContest.Api/
COPY LiveContest.Core/LiveContest.Core.csproj LiveContest.Core/
COPY LiveContest.Infrastructure/LiveContest.Infrastructure.csproj LiveContest.Infrastructure/
RUN dotnet restore LiveContest.Api/LiveContest.Api.csproj

COPY . .
RUN dotnet publish LiveContest.Api/LiveContest.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:5000
EXPOSE 5000
ENTRYPOINT ["dotnet", "LiveContest.Api.dll"]
