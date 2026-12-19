FROM mcr.microsoft.com/dotnet/sdk:10.0 AS compilacion
WORKDIR /src
COPY Agromar.Dominio/ ./Agromar.Dominio/
COPY Agromar.Aplicacion/ ./Agromar.Aplicacion/
COPY Agromar.Infraestructura/ ./Agromar.Infraestructura/
COPY Agromar.Api/ ./Agromar.Api/
RUN dotnet publish Agromar.Api/Agromar.Api.csproj -c Release -o /publicado

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=compilacion /publicado/ ./
RUN mkdir -p /app/claves && chown "$APP_UID" /app/claves
ENV ASPNETCORE_HTTP_PORTS=8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Agromar.Api.dll"]
