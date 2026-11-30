# On-site demo (DEVELOPMENT ONLY): one image per published .NET host. make-bundle.ps1 builds it with the host's
# published folder as the context: docker build -f Dockerfile -t <name> --build-arg DLL=<entry dll> <publish folder>
# The entry assembly is the service's command in compose.yaml. No shell in between: sh drops environment variables
# whose names have a dash (ConnectionStrings__tenant-data).
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY . /app
ARG DLL
RUN test -f "/app/$DLL"
ENTRYPOINT ["dotnet"]
