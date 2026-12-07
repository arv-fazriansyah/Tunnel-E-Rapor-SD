# Tunnel E-Rapor SD

Cara online kan erapor dengan cloudflare dengan Aplikasi desktop Windows portable single-file `.exe` dapat mengelola **Cloudflare Quick Tunnel** + **PHP server (CodeIgniter 4)** bagi aplikasi **E-Rapor SD**.

Mengotomatisasi start/stop tunnel, update `.env` `app.baseURL`, serta pemulihan `.env` secara byte-identik saat tunnel dihentikan.

---

### 📸 Screenshot

| Start (Siap) | Tunnel Aktif |
|:---:|:---:|
| ![Start](screenshots/start.png) | ![Tunnel Aktif](screenshots/tunel%20aktif.png) |

*Window compact 360×448 dengan UI Dark-Navy modern*

---

## ✨ Fitur Utama

| Fitur | Detail |
|-------|--------|
| **Single `.exe` Ringan** | ~13,25 MB, tidak butuh install Python, cloudflared, atau runtime tambahan di Windows 10/11 |
| **Bundled `cloudflared`** | Dikompresi LZMA (~13 MB dari 53 MB) sebagai embedded resource → diekstrak ke `%TEMP%\SchoolTunnel\` saat runtime |
| **Auto-detect Path** | Cari instalasi e-rapor di folder exe, parent folder, `C:\` (folder mengandung `erapor`/`e-rapor`/`rapor`/`e_rapor`), `C:\e-rapor`, `C:\Program Files\e-rapor`, `C:\xampp\htdocs\e-rapor`, `C:\laragon\www\e-rapor` |
| **Byte-identical `.env` Restore** | Backup penuh `.env` (`tunnel-state\.env.bak`) + fallback `env-baseurl-line.orig` |
| **Async Stream Draining** | `BeginOutputReadLine()` & `BeginErrorReadLine()` pada `cloudflared.exe` dan `php.exe` mencegah pipe buffer (4 KB) deadlock |
| **Single-instance Lock** | `TcpListener` pada `127.0.0.1:47231` mencegah aplikasi dijalankan ganda |
| **Modern Dark-Navy WPF UI** | Vector UI native HiDPI (`PerMonitorV2`), dark title bar (`DwmSetWindowAttribute`), multi-size icon (`16×16`–`128×128`), window compact `360×448` |

---

## 📥 Instalasi

### Cara Cepat (Download Release)
1. Buka [Releases](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases)
2. Download `Tunnel E-Rapor SD.exe` dari release terbaru
3. Letakkan file `.exe` di folder instalasi E-Rapor SD (sejajar folder `php/` dan `wwwroot/`)
4. Jalankan `Tunnel E-Rapor SD.exe` (double-click)

### Persyaratan Sistem
- **OS**: Windows 10 / 11 (64-bit)
- **Runtime**: .NET Framework 4.8 (sudah built-in di Windows 10/11)
- **E-Rapor SD**: Harus sudah terinstall dengan struktur:
  ```
  <folder-e-rapor>/
  ├── php/
  │   └── php.exe
  └── wwwroot/
      ├── spark
      └── .env
  ```

---

## 🚀 Cara Penggunaan

### 1. Penempatan File
Letakkan `Tunnel E-Rapor SD.exe` di salah satu lokasi:
- Folder root instalasi E-Rapor SD (sejajar `php/` dan `wwwroot/`) — **direkomendasikan**
- Atau folder manapun, aplikasi akan auto-detect lokasi E-Rapor SD

### 2. Jalankan Aplikasi
- Double-click `Tunnel E-Rapor SD.exe`
- Jika muncul Windows Defender SmartScreen → "More info" → "Run anyway"

### 3. Mulai Tunnel
- Klik tombol **"Mulai Tunnel"** (biru)
- Status berubah: "Memulai..." → "Menghubungkan ke Cloudflare..."
- Tunggu hingga status: **"Tunnel Aktif"** (badge hijau + checklist)
- URL Cloudflare muncul di kartu status (contoh: `https://abc-123.trycloudflare.com`)

### 4. Akses E-Rapor SD
- **Klik teks URL** → menyalin ke clipboard
- **Klik ikon panah kanan** → buka langsung di browser default
- Buka URL tersebut dari perangkat lain (HP, laptop lain) untuk akses E-Rapor SD

### 5. Hentikan Tunnel
- Klik tombol **"Hentikan Tunnel"** (merah)
- Atau tutup window → pilih **"Hentikan dan keluar"**
- `.env` otomatis dipulihkan ke kondisi semula (byte-identik)

---

## 📁 Struktur Folder yang Dibutuhkan

```
C:\e-rapor\                 (atau lokasi instalasi Anda)
├── php/
│   └── php.exe             (PHP CLI, biasanya PHP 8.1+)
├── wwwroot/
│   ├── spark               (CodeIgniter 4 CLI entry point)
│   ├── .env                (Konfigurasi CodeIgniter)
│   └── ...                 (file aplikasi lain)
├── tunnel-state/           (dibuat otomatis)
│   ├── .env.bak            (Backup byte-identik .env)
│   ├── env-baseurl-line.orig (Backup baris app.baseURL asli)
│   ├── php.pid             (PID proses PHP)
│   ├── tunnel.pid          (PID proses cloudflared)
│   └── tunnel.url          (URL tunnel terakhir)
└── Tunnel E-Rapor SD.exe   (Letakkan di sini)
```

---

## ⚙️ Konfigurasi Lanjutan

### Variabel Lingkungan (Opsional)
Buat file `.env` di folder yang sama dengan exe untuk override:
```env
# Port PHP server (default: 8080)
PHP_PORT=8080

# Protocol Cloudflare (default: http2)
CF_PROTOCOL=http2

# Timeout ambil URL tunnel detik (default: 40)
TUNNEL_TIMEOUT=40
```

### Firewall / Antivirus
- Izinkan `Tunnel E-Rapor SD.exe` akses jaringan (outbound ke Cloudflare)
- Izinkan `php.exe` listen di `127.0.0.1:8080` (local only)
- Izinkan `cloudflared.exe` outbound ke `*.trycloudflare.com:443`

---

## 🛠️ Build dari Source

### Prasyarat
- Windows 10/11 dengan .NET Framework 4.8 SDK (atau Visual Studio Build Tools)
- `csc.exe` tersedia di `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`

### Kompresi `cloudflared.exe` (jika update)
```powershell
# Download cloudflared terbaru
curl -L -o cloudflared.exe https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe

# Kompres LZMA (butuh Python + lzma module)
python -c "import lzma, struct; d=open('cloudflared.exe','rb').read(); c=bytearray(lzma.compress(d,format=lzma.FORMAT_ALONE,preset=9)); c[5:13]=struct.pack('<Q',len(d)); open('csharp/cloudflared.exe.lzma','wb').write(c)"
```

### Build Command (PowerShell)
```powershell
cd C:\path\to\Tunnel-E-Rapor-SD

C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /platform:anycpu `
  "/out:dist\Tunnel E-Rapor SD.exe" `
  /win32icon:ico\app.ico `
  /win32manifest:csharp\app.manifest `
  /resource:csharp\cloudflared.exe.lzma,cloudflared.exe.lzma `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll `
  csharp\SchoolTunnel.cs `
  csharp\LzmaDecoder.cs
```

**Output**: `dist\Tunnel E-Rapor SD.exe` (~13,25 MB)

---

## 🔧 Troubleshooting

| Masalah | Solusi |
|---------|--------|
| **"Komponen hilang: PHP"** | Pastikan folder `php/php.exe` ada di lokasi instalasi E-Rapor SD |
| **"Komponen hilang: spark"** | Pastikan `wwwroot/spark` ada (CodeIgniter 4) |
| **"Komponen hilang: .env"** | Pastikan `wwwroot/.env` ada |
| **"URL tunnel tidak muncul"** | Cek koneksi internet, firewall, atau coba lagi (Cloudflare kadang lambat) |
| **"PHP gagal start"** | Cek port 8080 tidak dipakai program lain: `netstat -ano \| findstr :8080` |
| **Aplikasi tidak bisa dibuka** | Klik kanan → "Run as administrator", atau cek Windows Defender |
| **Tunnel sudah berjalan (error)** | Hanya boleh 1 instance. Tutup yang lain atau restart PC |

---

## 📦 Arsitektur Teknis

```
Tunnel E-Rapor SD.exe (C# WPF, .NET Framework 4.8)
├── SchoolTunnel.cs
│   ├── TunnelManager class
│   │   ├── ExtractCloudflared() → dekompresi LZMA ke %TEMP%\SchoolTunnel\
│   │   ├── StartAll() → StartTunnel() + WriteEnvBaseUrl() + StartPhp()
│   │   ├── StopAll() → StopTunnel() + StopPhp() + RestoreEnv()
│   │   └── FindEraporRoot() → auto-detect folder php\ & wwwroot\
│   ├── MainWindow class (WPF Vector UI)
│   │   ├── BuildVisualTree() / BuildShieldLogo()
│   │   ├── ApplyState() → ready \| connecting \| active \| stopping \| error
│   │   ├── OnLog() / OnToggleClick() / CopyUrl()
│   │   └── EnableDarkTitleBar() (dwmapi.dll)
│   └── Program.Main() → single-instance lock port 47231
├── LzmaDecoder.cs (decoder LZMA1 murni C#)
└── Embedded Resources
    ├── cloudflared.exe.lzma (~13,18 MB)
    ├── ico\app.ico (16, 24, 32, 48, 64, 128 px)
    └── csharp\app.manifest (PerMonitorV2 DPI awareness)
```

---

## 📝 Changelog

| Versi | Tanggal | Perubahan |
|-------|---------|-----------|
| **1.4.0** | 2026-12-07 | Badge status tidak lagi meloncat 34 px saat tunnel aktif; notifikasi "✓ URL disalin ke clipboard" tampil di baris subjudul (tanpa menggeser layout) |
| **1.3.0** | 2026-12-06 | Window compact 360×448, Viewbox auto-scaling, GitHub Actions CI/CD |
| **1.2.0** | 2026-12-06 | Kompresi LZMA (`LzmaDecoder.cs` + `cloudflared.exe.lzma`) → ~13,25 MB |
| **1.1.0** | 2026-12-06 | Migrasi ke C# WPF (.NET 4.8), UI dark-navy futuristik, `PerMonitorV2` HiDPI |
| **1.0.0** | 2026-12-06 | Initial release (Python + CustomTkinter/PyInstaller) |

---

## 📄 Lisensi

MIT License — bebas digunakan, dimodifikasi, dan didistribusikan.

---

## 📧 Support & Kontak

**Email**: [arvib@fazriansyah.eu.org](mailto:arvib@fazriansyah.eu.org)

**GitHub**: [arv-fazriansyah/Tunnel-E-Rapor-SD](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD)

**Issues**: [Laporkan bug / request fitur](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/issues)

---

## 🙏 Acknowledgments

- [Cloudflare cloudflared](https://github.com/cloudflare/cloudflared) — Quick Tunnel
- [CodeIgniter 4](https://codeigniter.com/) — Framework PHP E-Rapor SD
- [.NET Framework 4.8](https://dotnet.microsoft.com/) — Runtime WPF
- [LZMA SDK](https://www.7-zip.org/sdk.html) — Kompresi cloudflared
