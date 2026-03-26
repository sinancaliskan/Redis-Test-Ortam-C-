#   Redis Sentinel Bağlantı Test Konsolu

Redis Sentinel ve Single Instance Redis bağlantılarını test etmek için geliştirilmiş .NET konsol uygulamasıdır.

---

##  Amaç

Bu araç ile:

* Sentinel node erişilebilirliği test edilir
* Master / Replica bilgileri çekilir
* Redis bağlantısı doğrulanır
* Okuma / yazma işlemleri test edilir
* Failover sonrası durum analiz edilebilir

---

##  Gereksinimler

* .NET 6 / 7 / 8
* Redis (Sentinel yapı veya single instance)

NuGet paketleri:

```bash
dotnet add package StackExchange.Redis
dotnet add package Microsoft.Extensions.Configuration
dotnet add package Microsoft.Extensions.Configuration.Json
dotnet add package Microsoft.Extensions.Configuration.CommandLine
dotnet add package Microsoft.Extensions.Configuration.EnvironmentVariables
dotnet add package Microsoft.Extensions.Configuration.Binder
```

---

##   Konfigürasyon

`appsettings.json` dosyası ile çalışır.

### Örnek:

```json
{
  "environment": "PROD",
  "sentinelHosts": [
    "111.221.222.001",
    "111.221.222.002" 
  ],
  "sentinelPort": 26394,
  "redisPort": 6394,
  "masterName": "webmaster",

  "uatHost": "127.0.0.1",
  "uatPort": 6379,

  "aclUsername": "default",
  "aclPassword": "password",

  "database": 0,
  "testKeyPrefix": "sentineltest:",
  "writeCount": 5,
  "readCount": 5,
  "ttlSeconds": 60,

  "connectTimeout": 5000,
  "syncTimeout": 3000,
  "asyncTimeout": 3000
}
```

---

## 🧪 Çalıştırma

### Default (appsettings.json ile)

```bash
dotnet run
```

---

### Ortam override

```bash
dotnet run -- --environment UAT
```

---

### Config dosyasını değiştirme

```bash
dotnet run -- --configFile C:\config.json
```

---

### CLI ile override

```bash
dotnet run -- --aclUsername admin --aclPassword 123456
```

---

## 🧭 Çalışma Modları

### 🔴 PROD (Sentinel Mode)

* Sentinel node’lara TCP bağlantı testi
* Redis port kontrolü
* Sentinel bağlantısı
* Master discovery
* Replica listesi
* Read / Write test

---

### 🟡 UAT (Single Instance)

* Direkt Redis bağlantısı
* Read / Write test

---

## 📊 Test Adımları

### Sentinel Mode:

1. Sentinel TCP bağlantı testi
2. Redis port testi
3. Sentinel bağlantısı
4. Master / Replica sorgulama
5. Read / Write testi

---

## 📌 Örnek Çıktı

```text
Sentinel Host  : 111.221.222.001, 111.221.222.002
Sentinel Count : 2

══════ SENTINEL BAĞLANTI TESTİ BAŞLIYOR ══════

✓ 111.221.222.001:26394
✓ 111.221.222.002:26394

Master bulundu → 1111.221.222.001:6394
Bağlantı başarılı (15 ms)

PING: 1.2 ms
SET başarılı
GET başarılı
```

---

## ⚠️ Bilinen Hatalar

### ❌ No endpoints specified

Sebep:

* `sentinelHosts` boş

Çözüm:

* `appsettings.json` doğru mu kontrol et
* JSON array formatında olduğundan emin ol
* Config dosyasının output klasöründe olduğuna bak

---

### ❌ Master endpoint IPEndPoint değil

Sebep:

* Sentinel yanlış cevap dönüyor
* DNS endpoint olabilir

---

## 🔐 Güvenlik

* ACL kullanıcı/şifre destekler
* Şifre loglarda maskelenir

---

## 🧠 Notlar

* Sentinel discovery manuel yapılır (auto failover değil test amaçlı)
* ConnectionMultiplexer doğrudan master’a bağlanır
* Replica bağlantısı test edilmez (isteğe bağlı eklenebilir)

---

## 🛠️ Geliştirme Önerileri

* Retry / fallback mekanizması
* Replica read test
* Failover simülasyonu
* Metrics export (Prometheus vs)

---

## 📦 Versiyon

```
v1.1
```

---

## 👨‍💻 Geliştirici

Polar Bilgisayar Ltd. Şti.
https://www.polarcomputer.com

---

## 📜 Lisans

Internal kullanım / özel proje
