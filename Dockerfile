# Uygulamanın tek imajı: API ve API'nin sunduğu Blazor dosyaları. Aynı imaj "migrate" ve "create-admin" komutlarını da çalıştırır.
# Taban sürümleri sabit: aynı commit her zaman aynı .NET ile çıkar. Yükseltirken iki satır birlikte değişir (SDK'nın içindeki
# çalışma zamanı, alttakinden yeni olmasın): https://github.com/dotnet/dotnet-docker

FROM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
WORKDIR /source

# Önce yalnızca proje dosyaları: kod değişince paketler yeniden indirilmez.
COPY src/Halisaha.Domain/Halisaha.Domain.csproj src/Halisaha.Domain/
COPY src/Halisaha.Application/Halisaha.Application.csproj src/Halisaha.Application/
COPY src/Halisaha.Infrastructure/Halisaha.Infrastructure.csproj src/Halisaha.Infrastructure/
COPY src/Halisaha.Ui/Halisaha.Ui.csproj src/Halisaha.Ui/
COPY src/Halisaha.Web/Halisaha.Web.csproj src/Halisaha.Web/
COPY src/Halisaha.Api/Halisaha.Api.csproj src/Halisaha.Api/
RUN dotnet restore src/Halisaha.Api/Halisaha.Api.csproj

COPY src/ src/
RUN dotnet publish src/Halisaha.Api/Halisaha.Api.csproj --configuration Release --no-restore --output /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble
LABEL org.opencontainers.image.source="https://github.com/BeratTansu/halisaha-platform"
WORKDIR /app

# Data Protection anahtarları buraya bağlanan volume'da durur. Boş volume ilk bağlanışta klasörün sahibini alır; klasör burada
# açılmasaydı volume root'un olur ve uygulama (root değil) yazamadığı için açılmazdı.
RUN install --directory --owner=$APP_UID --group=$APP_UID --mode=700 /keys

COPY --from=build /app .

# Uygulama root değil; dosyaların sahibi root, yani uygulama kendi kodunu değiştiremez.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Halisaha.Api.dll"]
