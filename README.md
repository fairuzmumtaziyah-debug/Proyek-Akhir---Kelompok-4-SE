# 🚗 VR Car Parking Simulator – Kelompok 4

## 📌 Deskripsi Proyek

**VR Car Parking Simulator** merupakan proyek akhir mata kuliah Software Engineering yang dikembangkan menggunakan Unity. Proyek ini berupa simulasi parkir mobil di lingkungan kampus Universitas Pembangunan Nasional Veteran Jakarta (UPNVJ).

Aplikasi ini dirancang untuk membantu mahasiswa dan pengunjung kampus memahami proses parkir mobil, mulai dari memasuki area parkir, mengoperasikan kendaraan, mencari posisi parkir, hingga memarkirkan kendaraan sesuai dengan garis dan batas slot yang telah ditentukan.

Proyek ini dilengkapi dengan sistem kecerdasan buatan (Artificial Intelligence) menggunakan algoritma **Random Forest** untuk memberikan penilaian terhadap posisi kendaraan ketika parkir.

## 🎯 Tujuan Proyek

1. Mensimulasikan proses dan tata cara parkir mobil di lingkungan kampus UPN Veteran Jakarta.
2. Memberikan pengalaman interaktif dalam mengendarai dan memarkirkan kendaraan.
3. Mengimplementasikan kecerdasan buatan untuk menilai kerapian posisi parkir kendaraan.
4. Menerapkan optimasi performa agar simulasi dapat berjalan lebih efisien.
5. Memberikan pengalaman belajar mengenai sistem parkir melalui lingkungan tiga dimensi.

## ✨ Fitur Utama

### 1. Simulasi Lingkungan Kampus 3D
- Lingkungan kampus UPN Veteran Jakarta dalam bentuk tiga dimensi.
- Objek gedung, jalan, area parkir, dan fasilitas pendukung.
- Kendaraan Ferrari 458 Speciale sebagai kendaraan utama.
- Objek pendukung seperti mesin tiket dan palang parkir.

### 2. Kontrol dan Interaksi Kendaraan
- Mengendalikan kendaraan menggunakan keyboard.
- Mengatur sudut pandang kamera kendaraan.
- Membuka dan menutup pintu mobil.
- Masuk dan keluar dari kendaraan.
- Menggunakan sistem fisika kendaraan dengan Rigidbody dan WheelCollider.

### 3. Sistem Palang Parkir
- Simulasi mekanisme palang parkir.
- Animasi palang menggunakan Animator Controller.
- Palang dapat membuka dan menutup melalui sistem kontrol.

### 4. Artificial Intelligence (AI) – Random Forest
- Menggunakan algoritma Random Forest untuk mengklasifikasikan posisi parkir.
- Model AI dilatih menggunakan Python dan library Scikit-learn.
- Model disimpan dalam format JSON agar dapat digunakan di Unity.
- Menghasilkan tiga kategori penilaian:
  - Rapi
  - Kurang Rapi
  - Tidak Rapi
- Menggunakan batas vote agreement minimal 75%.
- Menggunakan tiga pembacaan berturut-turut untuk menjaga kestabilan keputusan.

### 5. Tracking dan Reliability
- Memantau posisi dan arah kendaraan terhadap slot parkir.
- Menghitung tingkat keandalan pembacaan (tracking reliability).
- Menggunakan status Stable, Degraded, dan Lost.
- Membatalkan penilaian apabila pelacakan tidak dapat dipercaya.
- Mengulang proses penilaian setelah pelacakan kembali stabil.

### 6. Pseudo-Haptic Feedback
- Memberikan umpan balik visual ketika roda kendaraan menginjak garis parkir.
- Garis parkir berubah menjadi merah.
- Menampilkan peringatan ketika kendaraan belum berada pada posisi parkir yang benar.

### 7. Optimasi Performa
- Menggunakan sistem Culling untuk mengurangi objek yang dirender.
- Mengatur jarak tampilan objek dan bayangan.
- Mengimplementasikan GPU Instancing.
- Menyediakan lima preset optimasi: Off, Quality, Balanced, Performance, dan UltraPerformance.
- Mendukung pengaturan Level of Detail (LOD).

### 8. Tutorial dan Antarmuka
- Menampilkan panel panduan sebelum simulasi dimulai.
- Memberikan informasi kontrol kendaraan kepada pengguna.
- Menyediakan antarmuka penilaian parkir dan informasi performa.

## 🛠️ Teknologi yang Digunakan

| Teknologi | Kegunaan |
|---|---|
| Unity 6 | Pengembangan simulasi 3D |
| C# | Pemrograman dan pengembangan sistem |
| Python | Pelatihan model AI |
| Scikit-learn | Implementasi algoritma Random Forest |
| JSON | Penyimpanan model AI |
| Rigidbody | Simulasi fisika kendaraan |
| WheelCollider | Simulasi roda dan pergerakan kendaraan |
| Animator Controller | Pengaturan animasi objek |

## 🎮 Kontrol Permainan

| Tombol | Fungsi |
|---|---|
| W | Bergerak maju |
| A | Belok kiri |
| S | Bergerak mundur |
| D | Belok kanan |
| Klik kanan + Mouse | Mengatur pandangan |
| E | Masuk dan keluar kendaraan |
| F | Membuka dan menutup pintu Ferrari |
| C | Mengganti kamera kendaraan |
| SPACE | Rem kendaraan |
| F3 | Mengganti preset optimasi |
| L | Mengaktifkan atau menonaktifkan LOD |
| U | Menampilkan atau menyembunyikan HUD pengukuran |
| K | Mencetak data pengukuran ke Console dalam format CSV |

## ⚙️ Cara Menjalankan Proyek

1. Pastikan Unity Hub telah terpasang pada komputer.
2. Gunakan Unity Editor versi **6000.6.10f1** sesuai versi proyek.
3. Unduh atau clone repository ini ke komputer.
4. Ekstrak file proyek apabila menggunakan format ZIP.
5. Buka Unity Hub.
6. Pilih menu **Add Project from Disk**.
7. Pilih folder utama proyek `Proyek-Akhir---Kelompok-4-SE-main`.
8. Buka proyek menggunakan Unity Editor.
9. Buka scene `Assets/Scenes/UPNVJ.unity`.
10. Tekan tombol **Play** untuk menjalankan simulasi.

## 📂 Struktur Folder

```text
Proyek-Akhir---Kelompok-4-SE-main/
│
├── Assets/
│   ├── Editor/
│   ├── JelajahKampus/
│   ├── Materials/
│   ├── Prefabs/
│   ├── Scenes/
│   │   └── UPNVJ.unity
│   ├── Scripts/
│   ├── aset/
│   └── scrip/
│       ├── Ferrari/
│       ├── Folder AI/
│       │   ├── ParkingAligmentData.cs
│       │   ├── ParkingDatasetCollector.cs
│       │   ├── RandomForestParkingAI.cs
│       │   └── parking_random_forest.json
│       ├── Palang Tiket/
│       ├── OptimasiParkirCulling.cs
│       ├── ParkingLine.cs
│       ├── ParkingLineHaptics.cs
│       ├── ParkingTutorialUI.cs
│       └── UniversalCarDriveController.cs
│
├── Packages/
│   ├── manifest.json
│   └── packages-lock.json
│
├── ProjectSettings/
│
└── .gitignore
```

## 👥 Anggota Kelompok

**Kelompok 4 – Realitas Virtual (VR)**

| No. | Nama | NIM | Tugas |
|---|---|---|---|
| 1 | Alfred Yosua | 2510511146 | Antarmuka dan Interaksi |
| 2 | Bryan Poda Panjaitan | 2510511130 | Objek dan Animasi |
| 3 | Fairuz Mumtaziyah Gornea | 2510511132 | Ketua dan Integrator |
| 4 | Muhammad Firmansyah | 2510511113 | Kecerdasan dan Pelacakan |
| 5 | Muhammad Naufal Alif Athallah | 2510511158 | Kinerja dan Optimasi |
| 6 | Rassya Febriano Maklin | 2510511199 | Lingkungan dan Pengujian |

## 📊 Hasil Optimasi

Berdasarkan pengujian pada laporan proyek, berikut perbandingan performa sebelum dan sesudah optimasi.

| Parameter | Sebelum (Off) | Sesudah (UltraPerformance) |
|---|---:|---:|
| Segitiga per frame | 2.167.576 | 164.009 |
| Waktu per bingkai | 12,1 ms | 4,1 ms |
| FPS | 83 | ±244 |
| Objek lolos culling | 4.052 | 74 |

Hasil optimasi menunjukkan:
- Jumlah segitiga per frame berkurang sebesar 92,4%.
- Waktu per bingkai berkurang sebesar 66,1%.
- Penggunaan segitiga per frame setelah optimasi telah memenuhi anggaran 200.000 segitiga.

## ⚠️ Batasan Proyek

Beberapa batasan yang masih terdapat pada proyek ini antara lain:

1. Dataset pelatihan AI masih terbatas pada 111 sampel.
2. Penilaian AI masih bergantung pada kualitas dan variasi dataset yang digunakan.
3. Vote agreement merupakan ukuran kesepakatan antar-pohon keputusan, bukan probabilitas akurasi model.
4. Sistem tracking menggunakan pemeriksaan konsistensi Transform dan Rigidbody, bukan sensor pelacakan sungguhan.
5. Sistem penilaian masih terikat pada satu slot parkir per pembacaan dan belum mendukung pemilihan slot terdekat secara otomatis.

## 📌 Informasi Proyek

- **Nama Proyek:** VR Car Parking Simulator
- **Kelompok:** 4
- **Jalur:** Realitas Virtual (VR)
- **Mata Kuliah:** Software Engineering
- **Institusi:** Universitas Pembangunan Nasional Veteran Jakarta
- **Fakultas:** Ilmu Komputer
- **Program Studi:** S1 Informatika

---

**VR Car Parking Simulator – Kelompok 4**

*Proyek Akhir Software Engineering – UPN Veteran Jakarta*
