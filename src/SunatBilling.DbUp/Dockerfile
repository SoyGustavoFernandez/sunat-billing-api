FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
ENV HUSKY=0
COPY nuget.config ./
COPY src/Directory.Build.props src/
COPY src/SunatBilling.DbUp/ src/SunatBilling.DbUp/
RUN dotnet publish src/SunatBilling.DbUp/SunatBilling.DbUp.csproj -c Release -o /app /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /app .
USER $APP_UID
ENTRYPOINT ["dotnet", "SunatBilling.DbUp.dll"]
