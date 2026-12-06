# Dokumentasi Tunnel E-Rapor SD

## Overview
Aplikasi desktop Windows portable single-file `.exe` berbasis **C# WPF (.NET Framework 4.8)** untuk mengelola Cloudflare Quick Tunnel + PHP server (CodeIgniter 4) bagi aplikasi E-Rapor SD. Mengotomatisasi start/stop tunnel, update `.env` `app.baseURL`, serta pemulihan `.env` secara byte-identik saat tunnel dihentikan.

---

## Fitur Utama

| Fitur | Detail |
|-------|--------|
| **Single `.exe` Ringan** | ~13,25 MB (`13.897.728` bytes), tidak butuh install Python, cloudflared, atau runtime tambahan di Windows 10/11 |
| **Bundled `cloudflared.exe.lzma`** | Dikompresi LZMA (~13,18 MB dari 53 MB) sebagai embedded resource → diekstrak ke `%TEMP%\SchoolTunnel\cloudflared.exe` saat runtime via `LzmaDecoder.cs` |
| **Auto-detect path** | Cari instalasi e-rapor di folder exe, parent folder, `C:\` (folder mengandung `erapor`/`e-rapor`/`rapor`/`e_rapor`), `C:\e-rapor`, `C:\Program Files\e-rapor`, `C:\xampp\htdocs\e-rapor`, `C:\laragon\www\e-rapor` |
| **Byte-identical `.env` restore** | Backup penuh `.env` (`tunnel-state\.env.bak`) + fallback `env-baseurl-line.orig` |
| **Async stream draining** | `BeginOutputReadLine()` & `BeginErrorReadLine()` pada `cloudflared.exe` dan `php.exe` mencegah pipe buffer (4 KB) deadlock |
| **Single-instance lock** | `TcpListener` pada `127.0.0.1:47231` mencegah aplikasi dijalankan ganda |
| **Modern Dark-Navy WPF UI** | Vector UI native HiDPI (`PerMonitorV2`), dark title bar (`DwmSetWindowAttribute`), multi-size icon (`16×16`–`128×128`) |

---

## Arsitektur

```
dist\Tunnel E-Rapor SD.exe (C# WPF, .NET Framework 4.8)
├── csharp\SchoolTunnel.cs
│   ├── TunnelManager class
│   │   ├── ExtractCloudflared() → dekompresi cloudflared.exe.lzma ke %TEMP%\SchoolTunnel\ via LzmaHelper
│   │   ├── StartAll() → StartTunnel() + WriteEnvBaseUrl() + StartPhp()
│   │   ├── StopAll() → StopTunnel() + StopPhp() + RestoreEnv()
│   │   └── FindEraporRoot() → auto-detect folder php\ & wwwroot\
│   ├── MainWindow class (WPF Vector UI)
│   │   ├── BuildVisualTree() / BuildShieldLogo()
│   │   ├── ApplyState() → ready | connecting | active | stopping | error
│   │   ├── OnLog() / OnToggleClick() / CopyUrl()
│   │   └── EnableDarkTitleBar() (dwmapi.dll)
│   └── Program.Main() → single-instance lock port 47231
├── csharp\LzmaDecoder.cs (decoder LZMA1 murni C#)
└── Embedded Resources
    ├── cloudflared.exe.lzma (~13,18 MB)
    ├── ico\app.ico (16, 24, 32, 48, 64, 128 px)
    └── csharp\app.manifest (PerMonitorV2 DPI awareness)
```

---

## Flow Kerja

### Start Tunnel
1. User klik **"Mulai Tunnel"** (tombol pill gradasi biru).
2. Status berubah menjadi **"Memulai..."** (`Menghubungkan ke Cloudflare...`), tombol berubah menjadi **"Hentikan Tunnel"** (merah).
3. Background task menjalankan `TunnelManager.StartAll()`:
   - Cek prasyarat: `php\php.exe`, `wwwroot\spark`, `wwwroot\.env`, dan `cloudflared.exe`.
   - Jalankan `cloudflared.exe tunnel --url http://127.0.0.1:8080 --no-autoupdate --protocol http2` dengan async `OutputDataReceived` / `ErrorDataReceived`, lalu tangkap URL `https://*.trycloudflare.com`.
   - Simpan baris asli `app.baseURL` ke `tunnel-state\env-baseurl-line.orig`, backup `.env` ke `tunnel-state\.env.bak`, dan tulis `app.baseURL = 'https://.../'` ke `wwwroot\.env`.
   - Jalankan `php.exe spark serve --host 127.0.0.1 --port 8080` di `wwwroot\` dengan async stdout/stderr draining hingga port `8080` listening.
4. UI beralih ke state **"Tunnel Aktif"** (`Akses E-Rapor SD Anda sudah terhubung`):
   - Badge perisai berubah hijau, lingkaran centang hijau menyala di atas kartu status.
   - Pill URL tampil di dalam kartu status (klik teks URL untuk menyalin ke clipboard, klik ikon kanan untuk membuka di browser).

### Stop Tunnel
1. User klik **"Hentikan Tunnel"** (atau menutup window saat tunnel aktif dan memilih **Yes** pada dialog konfirmasi).
2. Status berubah menjadi **"Menghentikan..."**, tombol dinonaktifkan sementara.
3. Background task menjalankan `TunnelManager.StopAll()`:
   - Hentikan process tree `cloudflared` (via `tunnel.pid` + `taskkill /IM cloudflared.exe /F`).
   - Hentikan process tree `php` (via `php.pid` + `netstat` port `8080`).
   - Pulihkan `wwwroot\.env` dari `tunnel-state\.env.bak` (atau fallback `env-baseurl-line.orig`).
4. UI kembali ke state **"Siap"**.

---

## Build & Deploy

### Prerequisites
- Windows 10 / 11 (`.NET Framework 4.8` & `csc.exe` sudah tersedia bawaan di `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`).
- Python + Pillow hanya diperlukan bila ingin men-generate ulang `ico\app.ico` atau `csharp\cloudflared.exe.lzma`.

### Compress `cloudflared.exe` dengan LZMA (jika `cloudflared.exe` diperbarui)
```powershell
python -c "import lzma, struct; d=open('cloudflared.exe','rb').read(); c=bytearray(lzma.compress(d,format=lzma.FORMAT_ALONE,preset=9)); c[5:13]=struct.pack('<Q',len(d)); open('csharp/cloudflared.exe.lzma','wb').write(c)"
```

### Build Command (PowerShell)
```powershell
cd C:\newappraporsd2025
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize+ /platform:anycpu `
  "/out:C:\newappraporsd2025\dist\Tunnel E-Rapor SD.exe" `
  /win32icon:C:\newappraporsd2025\ico\app.ico `
  /win32manifest:C:\newappraporsd2025\csharp\app.manifest `
  /resource:C:\newappraporsd2025\csharp\cloudflared.exe.lzma,cloudflared.exe.lzma `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationFramework.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll `
  /r:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll `
  C:\newappraporsd2025\csharp\SchoolTunnel.cs `
  C:\newappraporsd2025\csharp\LzmaDecoder.cs
```

### Output
- `C:\newappraporsd2025\dist\Tunnel E-Rapor SD.exe` (~13,25 MB)

---

## UI Specification

### Color Palette
| Role | RGB / Hex | Keterangan |
|------|-----------|------------|
| Background Gradient | `#070F2A` → `#09163A` → `#040A1C` | Deep dark navy dengan ambient blue glow |
| Accent Cyan | `#38BDF8` | Teks `E-Rapor SD`, ikon link, dan aksen garis |
| Status Card (Siap) | `rgba(12, 27, 62, 0.86)` / border `#30569A` | Translucent navy dengan ikon power |
| Status Card (Aktif) | `rgba(8, 34, 42, 0.89)` / border `#22C55E` | Translucent emerald dengan glow hijau |
| URL Pill | `rgba(6, 20, 36, 0.96)` / border `#1C4E60` | Teks URL `#67E8F9` |
| Button Start (Biru) | `#2582F6` → `#1848C3` | Pill gradasi biru + glow |
| Button Stop (Merah) | `#EB3A3A` → `#AF1616` | Pill gradasi merah + glow |
| Footer | `#CBD5E1` | Ikon amplop + `arvib@fazriansyah.eu.org` |

### Layout
- Window: **436 × 556** DIP (otomatis tajam di semua DPI scaling via `PerMonitorV2`), centered, minimize & close.
- Header: Logo perisai globe + badge status, divider vertikal, judul **Tunnel E-Rapor SD**, pill versi `v1.0.0`.
- Status Card: `CornerRadius = 16`, ikon status melayang di bagian atas, garis fading kiri-kanan, judul & subteks status, serta URL pill kondisional saat aktif.
- Action Button: Pill penuh tinggi `56`, ikon Play/Stop + teks tebal.
- Footer: Garis fading kiri-kanan + ikon email + `arvib@fazriansyah.eu.org`.

---

## File Structure

```
C:\newappraporsd2025\
├── csharp\
│   ├── SchoolTunnel.cs       # Source utama C# WPF (.NET 4.8)
│   ├── LzmaDecoder.cs        # Decoder LZMA1 murni C# untuk resource cloudflared
│   ├── app.manifest          # Manifest PerMonitorV2 DPI awareness
│   └── cloudflared.exe.lzma  # cloudflared terkompresi LZMA untuk embedded resource
├── ico\
│   ├── app.ico               # Multi-size icon (16, 24, 32, 48, 64, 128 px)
│   └── logo128.ico           # Sumber logo 128×128
├── dist\
│   └── Tunnel E-Rapor SD.exe # Executable final (~13,25 MB)
├── school_tunnel.py          # Source versi Python (legacy)
├── cloudflared.exe           # Binary cloudflared asli
└── dokumentasi.md            # File dokumentasi ini
```

---

## Changelog

| Versi | Tanggal | Perubahan |
|-------|---------|-----------|
| 1.2.0 | 2026-12-06 | Kompresi LZMA (`LzmaDecoder.cs` + `cloudflared.exe.lzma`) menurunkan ukuran `.exe` menjadi ~13,25 MB |
| 1.1.0 | 2026-12-06 | Migrasi ke C# WPF (.NET 4.8) ukuran ~18,02 MB, UI dark-navy futuristik sesuai desain, `PerMonitorV2` HiDPI, multi-size `app.ico`, async pipe draining untuk `cloudflared` & `php`, rename ke `Tunnel E-Rapor SD.exe` |
| 1.0.0 | 2026-12-06 | Initial release (Python + CustomTkinter/PyInstaller): auto-detect, start/stop, `.env` restore, single-instance lock |

---

## Support
Email: **arvib@fazriansyah.eu.org**
