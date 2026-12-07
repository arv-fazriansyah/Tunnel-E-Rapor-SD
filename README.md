# Mengonlinekan E-Rapor SD — Tunnel E-Rapor SD

[![Release](https://img.shields.io/github/v/release/arv-fazriansyah/Tunnel-E-Rapor-SD?style=flat-square)](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%2F%2011-0078D6?style=flat-square)](#yang-perlu-disiapkan)
[![Lisensi](https://img.shields.io/badge/lisensi-MIT-22c55e?style=flat-square)](#lisensi)

**Tunnel E-Rapor SD** membantu **mengonlinekan E-Rapor SD**: aplikasi e-Rapor yang biasanya hanya bisa dibuka di komputer sekolah kini bisa diakses dari rumah, dari HP, atau dari laptop guru lain lewat internet.

Caranya cukup satu klik. Aplikasi ini menyiapkan semuanya, menampilkan satu link untuk dibagikan, lalu mengembalikan pengaturan komputer seperti semula saat dihentikan. Tidak perlu IP publik, tidak perlu mengubah setting router, dan tidak perlu menyewa server.

> **Aplikasi E-Rapor SD** sendiri adalah aplikasi resmi Direktorat Sekolah Dasar. Unduh dan pasang dulu dari situs resminya: **[ditsd.kemendikdasmen.go.id](https://ditsd.kemendikdasmen.go.id)**.

---

## 📸 Tangkapan Layar

| Sebelum dinyalakan | Tunnel aktif |
|:---:|:---:|
| ![Siap](screenshots/start.png) | ![Tunnel Aktif](screenshots/tunel%20aktif.png) |

---

## Yang perlu disiapkan

- Komputer **Windows 10 atau 11** (64-bit)
- **E-Rapor SD sudah terpasang** di komputer tersebut — unduh dari [situs resmi E-Rapor SD](https://ditsd.kemendikdasmen.go.id)
- Koneksi internet (hanya saat dipakai)

---

## Cara Install (3 langkah)

1. **Unduh** file `Tunnel E-Rapor SD.exe` dari halaman [Releases](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases).
2. **Simpan** file itu di folder E-Rapor SD, satu tempat dengan folder aplikasinya.
   *(Disimpan di folder lain juga boleh — aplikasi akan mencari sendiri.)*
3. **Klik dua kali** file tersebut untuk membuka.

Jika Windows menampilkan peringatan, pilih **More info** → **Run anyway**. Tidak ada proses pemasangan lain dan tidak ada aplikasi tambahan yang perlu dipasang.

---

## Cara Menggunakan

1. Klik tombol **Mulai Tunnel**.
2. Tunggu sebentar sampai status berubah menjadi **Tunnel Aktif** (tanda centang hijau).
3. Sebuah **link** akan muncul, contohnya `https://nama-acak.trycloudflare.com`.
   - Klik link tersebut untuk **menyalin** (muncul tulisan "✓ URL disalin ke clipboard").
   - Klik ikon panah di sebelahnya untuk **membuka** di browser.
4. **Bagikan link** itu ke guru atau admin. Mereka bisa membuka E-Rapor SD dari mana saja, termasuk dari HP.
5. Setelah selesai, klik **Hentikan Tunnel**.

Saat dihentikan, komputer kembali seperti sebelum aplikasi dijalankan — tidak ada pengaturan yang tertinggal.

> **Catatan:** link bersifat sementara dan **berubah setiap kali tunnel dinyalakan**. Selama aplikasi masih berjalan, link itu tetap sama dan bisa dipakai bersama-sama.

---

## ❓ Pertanyaan yang Sering Muncul

**Apakah perlu IP publik atau mengubah router sekolah?**
Tidak. Tidak ada pengaturan jaringan sekolah yang perlu diubah.

**Apakah aplikasi ini gratis?**
Ya, gratis dan terbuka untuk umum.

**Apakah data nilai saya berubah atau hilang?**
Tidak. Aplikasi hanya menyesuaikan alamat akses sementara, lalu mengembalikannya seperti semula ketika dihentikan. Data nilai tidak disentuh.

**Siapa saja yang bisa membuka link-nya?**
Siapa pun yang memiliki link tersebut. Karena itu jangan menyebarkan link ke publik, dan hentikan tunnel setelah selesai digunakan.

**Apakah link-nya bisa dipakai terus?**
Link hanya berlaku selama aplikasi berjalan. Setiap kali dinyalakan ulang, link baru akan dibuat.

**Bisa dibuka dari HP atau laptop lain?**
Bisa, cukup buka link-nya di browser (Chrome, Edge, Safari, dan lainnya).

**Apakah harus memasang aplikasi lain?**
Tidak. Semuanya sudah ada di dalam satu file.

---

## 🔧 Jika Ada Kendala

| Masalah | Yang bisa dicoba |
|---------|------------------|
| Muncul pesan komponen tidak ditemukan | Pastikan E-Rapor SD sudah terpasang, lalu simpan aplikasi ini di folder E-Rapor SD |
| Link tidak muncul | Periksa koneksi internet, lalu hentikan dan mulai lagi |
| Aplikasi tidak mau terbuka | Klik kanan file → **Run as administrator**, atau izinkan di Windows Defender |
| Muncul pesan tunnel sudah berjalan | Tutup dulu jendela aplikasi yang lain, lalu buka kembali |

Masih bermasalah? Silakan buat laporan di [Issues](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/issues).

---

## 📝 Riwayat Versi

| Versi | Perubahan |
|-------|-----------|
| **1.4.0** | Tampilan status tidak lagi bergeser saat tunnel aktif; pemberitahuan "URL disalin" lebih jelas |
| **1.3.0** | Jendela lebih ringkas dan rapi |
| **1.2.0** | Ukuran file lebih kecil |
| **1.1.0** | Tampilan baru yang lebih modern |
| **1.0.0** | Rilis pertama |

---

## 📄 Lisensi

MIT License — bebas digunakan, dimodifikasi, dan dibagikan.

---

## 📧 Kontak

- **Laporan bug / usul fitur**: [GitHub Issues](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/issues)
- **Email**: [arvib@fazriansyah.eu.org](mailto:arvib@fazriansyah.eu.org)

---

## 🔗 Tautan Penting

- [Situs resmi E-Rapor SD — Direktorat Sekolah Dasar](https://ditsd.kemendikdasmen.go.id)
- [Unduh Tunnel E-Rapor SD (versi terbaru)](https://github.com/arv-fazriansyah/Tunnel-E-Rapor-SD/releases)
- [Cloudflare](https://www.cloudflare.com)

*Untuk pengembang: source code ada di folder `csharp/`, dan proses build otomatis berjalan lewat GitHub Actions.*
