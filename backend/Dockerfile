# Container image of the API, so the application can run on any container host.
# Build from the backend folder:  docker build -t fieldops-api .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first, so the package layer is cached while only source files change.
COPY Directory.Build.props Directory.Packages.props ./
COPY src/FieldOps.Api/FieldOps.Api.csproj src/FieldOps.Api/
COPY src/FieldOps.SharedKernel/FieldOps.SharedKernel.csproj src/FieldOps.SharedKernel/
COPY src/Modules/Identity/FieldOps.Modules.Identity/FieldOps.Modules.Identity.csproj src/Modules/Identity/FieldOps.Modules.Identity/
COPY src/Modules/Identity/FieldOps.Modules.Identity.Contracts/FieldOps.Modules.Identity.Contracts.csproj src/Modules/Identity/FieldOps.Modules.Identity.Contracts/
COPY src/Modules/Customers/FieldOps.Modules.Customers/FieldOps.Modules.Customers.csproj src/Modules/Customers/FieldOps.Modules.Customers/
COPY src/Modules/Customers/FieldOps.Modules.Customers.Contracts/FieldOps.Modules.Customers.Contracts.csproj src/Modules/Customers/FieldOps.Modules.Customers.Contracts/
COPY src/Modules/Operations/FieldOps.Modules.Operations/FieldOps.Modules.Operations.csproj src/Modules/Operations/FieldOps.Modules.Operations/
COPY src/Modules/Operations/FieldOps.Modules.Operations.Contracts/FieldOps.Modules.Operations.Contracts.csproj src/Modules/Operations/FieldOps.Modules.Operations.Contracts/
COPY src/Modules/Billing/FieldOps.Modules.Billing/FieldOps.Modules.Billing.csproj src/Modules/Billing/FieldOps.Modules.Billing/
COPY src/Modules/Billing/FieldOps.Modules.Billing.Contracts/FieldOps.Modules.Billing.Contracts.csproj src/Modules/Billing/FieldOps.Modules.Billing.Contracts/
RUN dotnet restore src/FieldOps.Api/FieldOps.Api.csproj

COPY src/ src/
RUN dotnet publish src/FieldOps.Api/FieldOps.Api.csproj --configuration Release --no-restore --output /app

# Chiseled runtime: no shell or package manager, runs as a non-root user.
# The "extra" variant includes time zone and culture data used to validate tenant settings.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS runtime
WORKDIR /app
COPY --from=build /app .
EXPOSE 8080
ENTRYPOINT ["dotnet", "FieldOps.Api.dll"]
