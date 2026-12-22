# SC Launcher

Starts your Star Citizen companion apps together with the RSI Launcher, and docks a small panel beside it so the rest are one click away. Windows 10 and 11, English and Turkish, nothing to install.

[Türkçe](#türkçe)

![The panel](help/img/panel-en.png)

## Download

1. Get `ScLauncher-1.2.0.zip` from the **Releases** section of this page.
2. Unzip the whole folder somewhere permanent and double-click `ScLauncher.exe`.
3. Tick the apps that should start automatically and click **Save and start**.

Windows may show "Windows protected your PC", because the program has no paid signing certificate. Click **More info**, then **Run anyway**, or build it yourself as described below.

## What it does

- Finds common companions by itself: VoiceAttack, GameGlass, opentrack, TrackIR, Beam Eye Tracker, FFB-Bridge, MOZA Cockpit and others. You can add any other program.
- Starts them in order, skips the ones already open, and starts the RSI Launcher last.
- The panel follows the RSI Launcher window and never takes the focus by itself.
- If you want, it closes itself, the apps it opened, or both after the RSI Launcher closes. Never while the game runs, and never by force.
- It only starts programs and reads the launcher window's position. It doesn't change the launcher or the game, uses no internet and collects no data.

Full guide: [PDF](pdf/Help%20%28English%29.pdf) or [plain text](text/Help%20%28English%29.txt)

## Build it yourself

Run `Build.ps1` in PowerShell. It uses the C# compiler included in Windows (.NET Framework 4.8). `Build-Help.ps1` makes the PDFs with Microsoft Edge.

Tests: `ScLauncher.exe -selftest <folder>`, and the same with `-selftest2` and `-selftest3`, run against stand-in apps and write `test-summary.md` into that folder.

---

## Türkçe

Star Citizen yardımcı uygulamalarını RSI Launcher ile birlikte başlatır; diğerlerini de launcher'ın yanındaki küçük panelde bir tık uzağında tutar. Windows 10 ve 11 için, Türkçe ve İngilizce, kurulum gerektirmez.

![Panel](help/img/panel-tr.png)

1. Bu sayfanın **Releases** bölümünden `ScLauncher-1.2.0.zip` dosyasını indir.
2. Klasörün tamamını kalıcı bir yere çıkar ve `ScLauncher.exe` dosyasına çift tıkla.
3. Otomatik açılmasını istediğin uygulamaları işaretle ve **Kaydet ve başlat** düğmesine bas.

Windows "Windows kişisel bilgisayarınızı korudu" uyarısını gösterirse **Ek bilgi**, sonra **Yine de çalıştır** seçeneğine tıkla. Programın ücretli imza sertifikası olmadığı için bu uyarı çıkabilir.

Ayrıntılı kılavuz: [PDF](pdf/Yardim%20%28Turkce%29.pdf) veya [düz metin](text/Yardim%20%28Turkce%29.txt)

---

## License

Copyright (c) 2026 TTeben. Free software under the [GNU General Public License, version 3](LICENSE): you may use, change and share it, and if you distribute a changed version, its source code must be available under the same licence. There is no warranty.

Unofficial fan-made tool, not affiliated with or endorsed by Cloud Imperium Games. Product names belong to their owners.
