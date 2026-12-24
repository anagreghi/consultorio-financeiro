# ---- build ----
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
# global.json fica de fora: ele fixa a versão do SDK da máquina de desenvolvimento,
# e a imagem oficial do SDK pode ter outra versão 10.0.x
COPY Directory.Build.props ./
COPY src/ConsultorioFinanceiro.Api/ConsultorioFinanceiro.Api.csproj src/ConsultorioFinanceiro.Api/
COPY src/ConsultorioFinanceiro.Contratos/ConsultorioFinanceiro.Contratos.csproj src/ConsultorioFinanceiro.Contratos/
COPY src/ConsultorioFinanceiro.Web/ConsultorioFinanceiro.Web.csproj src/ConsultorioFinanceiro.Web/
RUN dotnet restore src/ConsultorioFinanceiro.Api
COPY src/ src/
RUN dotnet publish src/ConsultorioFinanceiro.Api -c Release -o /app --no-restore

# ---- runtime ----
FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /app .
# o banco e as chaves do login ficam em /data, que precisa ser um disco persistente
RUN mkdir -p /data && chown app:app /data
USER app
ENV ASPNETCORE_HTTP_PORTS=8080 \
    Dados__Pasta=/data
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "ConsultorioFinanceiro.Api.dll"]
