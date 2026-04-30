FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy csproj and restore as distinct layers
COPY ["PdfSignatureVerifier/PdfSignatureVerifier.csproj", "PdfSignatureVerifier/"]
RUN dotnet restore "PdfSignatureVerifier/PdfSignatureVerifier.csproj"

# Copy everything else and build app
COPY . .
WORKDIR "/src/PdfSignatureVerifier"
RUN dotnet publish "PdfSignatureVerifier.csproj" -c Release -o /app/publish

# Final runtime image
FROM --platform=linux/amd64 mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Install system dependencies required for CRL downloading and C++ runtimes
RUN apt-get update && apt-get install -y \
    libc6 \
    libgcc-s1 \
    libstdc++6 \
    ca-certificates \
    libcurl4 \
    libssl3 \
    && rm -rf /var/lib/apt/lists/*

COPY --from=build /app/publish .
# The IIT (EUSign) libraries expect to be placed in specific hardcoded paths internally
RUN mkdir -p /opt/iit/eu/sw
COPY PdfSignatureVerifier/NativeLibs/linux-x64/* /opt/iit/eu/sw/

RUN mkdir -p /app/Certs

# Provide write access because EUSign creates configurations and caches (e.g. osign.conf)
RUN chmod -R 777 /app && chmod -R 777 /opt/iit/eu/sw && chmod -R 777 /app/Certs

# Expose path for dynamic loader so .NET can DllImport euscp.so
ENV LD_LIBRARY_PATH="/opt/iit/eu/sw"
# GOOGLE_APPLICATION_CREDENTIALS will be provided via volume mount
ENV GOOGLE_APPLICATION_CREDENTIALS="/app/service_account.json"
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "PdfSignatureVerifier.dll"]