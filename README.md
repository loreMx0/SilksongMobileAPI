# IRIS — Silksong Mobile Modding API

I HAVE STOPPED WORKING ON IT.

## Build (Linux)
Requires [.NET SDK 8.0+](https://dotnet.microsoft.com/) and mobile reference DLLs in `~/Projects/lib/`:
```bash
bash ~/Projects/build_silksong_mobile_api.bash
```
Outputs to `~/Projects/SilksongMobileAPI/00_IRIS/`.

## Logs
```bash
adb pull /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/LogOutput.log .
adb pull /storage/emulated/0/Android/data/com.game.silksong/files/BepInEx/ModLog.log .
```

## Pending API Bugs
- [ ] P2 softlock at Mantis Lords
- [ ] Mantis Lords & Sisters of Battle not ending properly
- [x] Pantheon boss skip button (`BossFixes.EnablePantheonBossSkip`)

## License
MIT — original compatibility bridge & UI code only (no game binaries or third-party mod assets).
