# one recipe for all our servers. compose.demo.yaml says which project it builds.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY . .
ARG PROJECT
RUN dotnet publish src/$PROJECT -c Release -o /app

# The second image has no compiler and no source code, only what the program needs to run.
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID