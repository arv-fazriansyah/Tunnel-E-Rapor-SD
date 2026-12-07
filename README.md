# Mengonlinekan E-Rapor SD — Tunnel E-Rapor SD

[![Release](https://img.shields.io/github/v/release/arv-fazriansyah/Tunnel-E-Rapor-SD?style=flat-square)](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?style=flat-square)](#persyaratan)
[![Lisensi](https://img.shields.io/badge/lisensi-MIT-22c55e?style=flat-square)](#lisensi)

**Tunnel E-Rapor SD** adalah aplikasi Windows portable satu file untuk **mengonlinekan E-Rapor SD** dalam satu klik. Aplikasi ini menyalakan server PHP (CodeIgniter 4) bawaan E-Rapor SD, membukanya ke internet lewat **Cloudflare Quick Tunnel**, lalu otomatis menulis `app.baseURL` baru ke `.env` — sehingga **E-Rapor SD online** dan bisa dibuka guru dari rumah, HP, atau laptop lain lewat HTTPS, **tanpa IP publik dan tanpa port forwarding**.

Saat tunnel dihentikan, `.env` dipulihkan **byte-identik** seperti sebelum tunnel dinyalakan. Tidak ada data nilai atau konfigurasi lain yang diubah.

> Cocok untuk operator sekolah yang perlu **mengonlinekan e-Rapor SD** cepat saat masa input nilai, tanpa menyewa VPS dan tanpa mengubah setting router/Mikrotik.

---

## 📸 Tangkapan Layar

| Sebelum tunnel (Siap) | Tunnel aktif |
|:---:|:---:|
| ![Start](screenshots/start.png) | ![Tunnel Aktif](screenshots/tunel%20aktif.png) |

*Window compact 360×448, UI Dark-Navy, ikon & teks tajam di HiDPI.*

---

## Kenapa perlu mengonlinekan E-Rapor SD?

E-Rapor SD adalah aplikasi berbasis web yang berjalan di komputer server sekolah. Secara default aplikasi ini hanya bisa dibuka dari komputer itu sendiri atau dari perangkat yang terhubung ke **WiFi/jaringan sekolah yang sama**.

Supaya guru bisa mengisi nilai **dari luar sekolah**, biasanya ada tiga jalan:

| Cara | Kendala |
|------|---------|
| IP publik + port forwarding | Perlu IP statis, setting NAT/Mikrotik, dan membuka port ke internet (berisiko) |
| VPS / cloud server | Biaya bulanan, data harus dipindah, instalasi ulang e-Rapor |
| **Cloudflare Quick Tunnel** (aplikasi ini) | Gratis, tidak buka port, tidak pindah data — cukup satu klik |

Cloudflare Tunnel membuat koneksi **keluar** (outbound) dari komputer sekolah ke jaringan Cloudflare. Tidak ada port yang dibuka di firewall, dan HTTPS aktif otomatis. Inilah cara paling sederhana untuk **mengonlinekan e-Rapor SD** tanpa menyentuh konfigurasi jaringan sekolah.

---

## ✨ Fitur Utama

| Fitur | Detail |
|-------|--------|
| **Satu file `.exe`** | ±13,3 MB, tanpa installer, tanpa Python/Node/runtime tambahan |
| **Cloudflared sudah dibundel** | `cloudflared` dikompres LZMA di dalam exe, diekstrak otomatis ke `%TEMP%\SchoolTunnel\` saat dijalankan |
| **Auto-detect folder e-Rapor SD** | Mencari folder yang punya `php\php.exe` + `wwwroot\spark` + `wwwroot\.env` (folder exe, parent, `C:\`, `C:\e-rapor`, `C:\xampp\htdocs\e-rapor`, `C:\laragon\www\e-rapor`, dll.) |
| **`app.baseURL` otomatis** | URL tunnel langsung ditulis ke `.env` tanpa edit manual |
| **`.env` dipulihkan byte-identik** | Backup penuh + fallback baris asli, jadi konfigurasi kembali seperti semula setelah tunnel berhenti |
| **Anti-deadlock** | Output `cloudflared` dan `php` dibaca async (`BeginOutputReadLine`) supaya tidak macet karena buffer penuh |
| **Satu instance saja** | Lock di `127.0.0.1:47231` mencegah aplikasi terbuka dua kali |
| **UI WPF native** | Dark-navy, dark title bar, ikon multi-size, `PerMonitorV2` (tidak blur di layar HiDPI) |

---

## Persyaratan

- **Windows 10 / 11 (64-bit)** — .NET Framework 4.8 sudah built-in
- **E-Rapor SD sudah ter-install** dengan struktur folder:

```
<folder-e-rapor>\
├── php\
│   └── php.exe
└── wwwroot\
    ├── spark
    └── .env
```

- Koneksi internet (hanya saat tunnel dipakai)

---

## Cara Install (3 langkah)

1. **Unduh** `Tunnel E-Rapor SD.exe` dari halaman [Releases](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases).
2. **Letakkan file** di folder instalasi E-Rapor SD, sejajar dengan folder `php\` dan `wwwroot\`. Contoh: `C:\e-rapor\Tunnel E-Rapor SD.exe`.
   *(Kalau diletakkan di folder lain juga boleh — aplikasi akan mencari folder E-Rapor SD sendiri.)*
3. **Klik dua kali** file tersebut. Jika muncul Windows SmartScreen → **More info** → **Run anyway**.

Tidak ada proses instalasi lain. Tidak perlu memasang `cloudflared`, PHP, atau driver apa pun.

---

## Cara Menggunakan

1. Klik tombol **Mulai Tunnel** (biru).
2. Tunggu beberapa detik sampai status berubah menjadi **Tunnel Aktif** dengan badge hijau.
3. **URL** `https://….trycloudflare.com` muncul di kartu status:
   - klik teks URL → **menyalin** ke clipboard (muncul notifikasi `✓ URL disalin ke clipboard`),
   - klik ikon panah → **membuka** di browser.
4. Bagikan URL tersebut ke guru/admin. Mereka bisa membuka E-Rapor SD dari mana saja, termasuk dari HP.
5. Setelah selesai, klik **Hentikan Tunnel** (merah). `.env` otomatis dipulihkan dan server PHP dimatikan.
   Jika window ditutup saat tunnel masih jalan, aplikasi menanyakan **Hentikan dan keluar**.

> **Catatan:** URL Quick Tunnel bersifat sementara dan **berubah setiap kali tunnel dimulai**. Selama aplikasi berjalan, URL itu tetap sama dan bisa dipakai bersama-sama.

---

## ❓ FAQ — Mengonlinekan E-Rapor SD

**Apakah perlu IP publik atau port forwarding?**
Tidak. Tunnel berjalan dari dalam ke luar (outbound) ke Cloudflare, jadi router dan firewall sekolah tidak perlu diubah.

**Apakah aplikasi ini gratis?**
Ya. Cloudflare Quick Tunnel tidak butuh akun, domain, atau kartu kredit. Aplikasi ini juga open source (MIT).

**Apakah data nilai ikut berubah atau terkirim ke Cloudflare?**
Tidak. Yang diubah hanya satu baris `app.baseURL` di `wwwroot\.env`, dan baris itu dikembalikan seperti semula saat tunnel dihentikan. Cloudflare hanya meneruskan trafik HTTP/HTTPS ke server sekolah.

**Apakah aman?**
Trafik memakai HTTPS. Namun URL Quick Tunnel bisa diakses siapa pun yang memiliki link-nya, jadi **jangan disebar ke publik** dan hentikan tunnel setelah selesai mengisi nilai. Untuk kebutuhan jangka panjang, gunakan Cloudflare Tunnel bernama + domain sekolah.

**Kenapa PHP hanya jalan di `127.0.0.1:8080`?**
Server PHP sengaja hanya listen di localhost supaya tidak terbuka ke jaringan sekolah. Akses publik sepenuhnya lewat tunnel.

**Apakah bisa dipakai untuk e-Rapor SMP/SMA atau Rapor SP?**
Aplikasi ini dibuat untuk struktur e-Rapor SD (`php\` + `wwwroot\`). Selama folder aplikasi punya struktur dan `.env` CodeIgniter yang sama, cara kerjanya juga sama.

**Kenapa URL tidak muncul?**
Biasanya karena koneksi internet lambat, firewall memblokir, atau Cloudflare sedang lambat merespons. Coba hentikan lalu mulai lagi (timeout default 40 detik).

---

## 🔧 Troubleshooting

| Masalah | Solusi |
|---------|--------|
| **"Komponen hilang: PHP"** | Pastikan `php\php.exe` ada di folder instalasi E-Rapor SD |
| **"Komponen hilang: spark"** | Pastikan `wwwroot\spark` ada (CodeIgniter 4) |
| **"Komponen hilang: .env"** | Pastikan `wwwroot\.env` ada |
| **"PHP gagal start"** | Port 8080 dipakai program lain — cek `netstat -ano \| findstr :8080`, tutup pemakainya atau ubah `PhpPort` di source lalu build ulang |
| **URL tunnel tidak muncul** | Cek internet/firewall, lalu ulangi; Cloudflare kadang butuh waktu |
| **Aplikasi tidak mau terbuka** | Jalankan sebagai administrator, atau cek Windows Defender |
| **"Tunnel sudah berjalan"** | Hanya boleh satu instance — tutup instance lain atau restart PC |

---

## ⚙️ Port & Konfigurasi

Saat ini konfigurasi ditulis tetap (hardcoded) di `csharp/SchoolTunnel.cs`:

| Konstanta | Nilai | Keterangan |
|-----------|-------|------------|
| `PhpPort` | `8080` | Port server PHP lokal (`127.0.0.1:8080`) |
| `CfProto` | `http2` | Protokol `cloudflared` |
| Timeout URL | `40` detik | Batas tunggu URL `trycloudflare.com` muncul |

Kalau port 8080 dipakai aplikasi lain, ubah `PhpPort` di source lalu build ulang (lihat bagian Build).

File yang dibuat aplikasi di `<folder-e-rapor>\tunnel-state\`:

| File | Isi |
|------|-----|
| `.env.bak` | Backup penuh `wwwroot\.env` |
| `env-baseurl-line.orig` | Baris `app.baseURL` asli (fallback) |
| `php.pid`, `tunnel.pid` | PID proses PHP & cloudflared |
| `tunnel.url` | URL tunnel terakhir |

---

## 🛠️ Build dari Source

Prasyarat: .NET Framework 4.8 SDK (atau Visual Studio Build Tools) dengan `csc.exe` di
`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`.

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

Output: `dist\Tunnel E-Rapor SD.exe` (±13,3 MB).

Kalau `cloudflared` perlu diperbarui, unduh versi Windows amd64 lalu kompres ulang:

```powershell
curl -L -o cloudflared.exe https://github.com/cloudflare/cloudflared/releases/latest/download/cloudflared-windows-amd64.exe
python -c "import lzma, struct; d=open('cloudflared.exe','rb').read(); c=bytearray(lzma.compress(d,format=lzma.FORMAT_ALONE,preset=9)); c[5:13]=struct.pack('<Q',len(d)); open('csharp/cloudflared.exe.lzma','wb').write(c)"
```

### Arsitektur singkat

```
Tunnel E-Rapor SD.exe (C# WPF, .NET Framework 4.8)
├── SchoolTunnel.cs
│   ├── TunnelManager   → StartAll / StopAll, .env backup & restore, auto-detect folder
│   ├── MainWindow      → UI vektor, ApplyState (ready|connecting|active|stopping|error)
│   └── Program.Main    → single-instance lock 127.0.0.1:47231
└── LzmaDecoder.cs      → dekompresi cloudflared.exe.lzma (LZMA1, C# murni)
```

---

## 📝 Changelog

| Versi | Tanggal | Perubahan |
|-------|---------|-----------|
| **1.4.0** | 2026-12-07 | Badge status tidak lagi meloncat saat tunnel aktif; notifikasi "✓ URL disalin ke clipboard" tampil di baris subjudul (tanpa menggeser layout) |
| **1.3.0** | 2026-12-06 | Window compact 360×448, Viewbox auto-scaling, GitHub Actions CI/CD |
| **1.2.0** | 2026-12-06 | Kompresi LZMA (`LzmaDecoder.cs` + `cloudflared.exe.lzma`) → ±13,3 MB |
| **1.1.0** | 2026-12-06 | Migrasi ke C# WPF (.NET 4.8), UI dark-navy futuristik, `PerMonitorV2` HiDPI |
| **1.0.0** | 2026-12-06 | Rilis awal (Python + CustomTkinter/PyInstaller) |

---

## 📄 Lisensi

MIT License — bebas dipakai, dimodifikasi, dan didistribusikan.

---

## 📧 Kontak & Dukungan

- **GitHub Issues**: [laporkan bug / usul fitur](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/issues)
- **Email**: [arvib@fazriansyah.eu.org](mailto:arvib@fazriansyah.eu.org)

### Kredit

[Cloudflare cloudflared](https://github.com/cloudflare/cloudflared) · [CodeIgniter 4](https://codeigniter.com/) · [.NET Framework 4.8](https://dotnet.microsoft.com/) · [LZMA SDK](https://www.7-zip.org/sdk.html)
