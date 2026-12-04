FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV HUSKY=0
COPY .editorconfig nuget.config ./
COPY src/ src/
RUN dotnet publish src/SunatBilling.WebApi/SunatBilling.WebApi.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
# The PDF renderer reads these two fonts from the system, the build fails if the package moves them
RUN apt-get update && apt-get install -y --no-install-recommends fonts-dejavu-core && rm -rf /var/lib/apt/lists/* \
    && test -r /usr/share/fonts/truetype/dejavu/DejaVuSans.ttf && test -r /usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "SunatBilling.WebApi.dll"]
