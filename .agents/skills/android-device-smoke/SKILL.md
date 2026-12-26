---
name: android-device-smoke
description: >-
  Runbook for testing the Recura Android APK on a connected physical device or
  emulator against an isolated local Docker smoke backend (adb reverse),
  auditing screens visually via android-cli, and tearing everything down cleanly.
  Use when the user asks to install/test the Android app on a phone/emulator,
  spin up a temporary Recura backend for mobile testing, visually audit Android
  screens, or clean up the test backend and APK.
---

# Recura Android Device Smoke Test

Use this workflow only when the user explicitly requests running, auditing, or
cleaning up the Android app on a device or emulator.

## Prerequisites

- Check connected device: `adb devices -l` (pick `<serial>`).
- Never touch the user's normal Docker project or `.env`; always use project
  `recura-android-smoke` and a temporary env file in the conversation `scratch/`
  directory.

## 1. Start Isolated Smoke Backend

1. Write `<scratch>/smoke.env` with non-conflicting loopback ports
   (`APP_BIND_ADDRESS=127.0.0.1`, `APP_PORT=18080`, `POSTGRES_PORT=15432`,
   `ALLOW_REGISTRATION=true`, `ALLOW_LAN_HTTP_WEBHOOKS=true`,
   `PUBLIC_BASE_URL=http://127.0.0.1:18080`, random `POSTGRES_PASSWORD`,
   32+ char `JWT_SECRET`, and `ENCRYPTION_KEY`).
2. Start stack (use `BypassSandbox: true` when sandbox hides Docker socket):
   `docker compose --env-file <scratch>/smoke.env -p recura-android-smoke up -d --build`
3. Verify API readiness:
   `curl -fsS http://127.0.0.1:18080/api/v1/auth/config`
   (Note: `/health` falls through to SPA; `/api/v1/auth/config` or `/api/v1/health` confirms API + migrations.)

## 2. Clean Reinstall APK & Tunnel

1. Build if needed: `cd android && ./gradlew assembleDebug --console=plain`
2. Uninstall previous build first (ignore failure if not installed):
   `adb -s <serial> uninstall io.github.mily260.recura || true`
3. Install fresh APK:
   `android install --device <serial> --apks android/app/build/outputs/apk/debug/app-debug.apk`
4. Forward phone loopback to host smoke backend:
   `adb -s <serial> reverse tcp:18080 tcp:18080`
5. Launch app:
   `adb -s <serial> shell am start -n io.github.mily260.recura/.MainActivity`
6. Tell the user to connect to `http://127.0.0.1:18080` (with local HTTP consent);
   the first registered account automatically receives Admin privileges.

## 3. Visual Audit (When Requested)

1. Read `android-cli`'s `references/interact.md` before calling `android layout`
   or `android screen`.
2. Inspect screens in both **Dark** and **Light** themes (always restore the
   user's original theme afterwards), checking status bar contrast, dialog chip
   wrapping, switches inside `AlertDialog`, and scroll restoration.

## 4. Full Cleanup (Mandatory When Done)

1. `docker compose --env-file <scratch>/smoke.env -p recura-android-smoke down -v`
2. `rm -f <scratch>/smoke.env`
3. `adb -s <serial> uninstall io.github.mily260.recura`
4. `adb -s <serial> reverse --remove-all`
