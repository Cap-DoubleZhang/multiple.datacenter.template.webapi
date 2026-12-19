# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Packages.props ./
COPY multiple.datacenter.template.sln ./
COPY multiple.datacenter.template.Common/multiple.datacenter.template.Common.csproj multiple.datacenter.template.Common/
COPY multiple.datacenter.template.Domain/multiple.datacenter.template.Domain.csproj multiple.datacenter.template.Domain/
COPY multiple.datacenter.template.IService/multiple.datacenter.template.IService.csproj multiple.datacenter.template.IService/
COPY multiple.datacenter.template.ServiceExtensions/multiple.datacenter.template.ServiceExtensions.csproj multiple.datacenter.template.ServiceExtensions/
COPY multiple.datacenter.template/multiple.datacenter.template.csproj multiple.datacenter.template/
COPY multiple.datacenter.template.Core/multiple.datacenter.template.Core.csproj multiple.datacenter.template.Core/
COPY multiple.datacenter.template.Dto/multiple.datacenter.template.Dto.csproj multiple.datacenter.template.Dto/
COPY multiple.datacenter.template.Repository/multiple.datacenter.template.Repository.csproj multiple.datacenter.template.Repository/
COPY multiple.datacenter.template.Service/multiple.datacenter.template.Service.csproj multiple.datacenter.template.Service/

RUN dotnet restore multiple.datacenter.template/multiple.datacenter.template.csproj

COPY . .
RUN dotnet publish multiple.datacenter.template/multiple.datacenter.template.csproj -c Release -o /app/publish /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8080

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "multiple.datacenter.template.dll"]
