# Soundbar Alive! (beta)

A small Windows app that plays a sound too deep or too quiet to hear, to stop an HDMI soundbar from switching itself off when the PC goes quiet.

It has been tried on one PC with one soundbar so far. Did it work on yours? Please [tell us](https://github.com/jasonostrander78/soundbar-alive/issues), with the soundbar's make and model.

## Use it

1. Download the zip from [Releases](https://github.com/jasonostrander78/soundbar-alive/releases) and unzip it into a folder you can keep, such as Documents.
2. Open `Soundbar Alive.exe`. Windows may warn about an unknown publisher, because the app isn't signed.
3. Choose your soundbar and tick **Start with Windows**.

There is no installer, and the app has no code that goes online. `Help.html` explains every setting.

## Build it

- Build: `powershell -ExecutionPolicy Bypass -File source\build.ps1`. It uses the C# compiler that comes with Windows.
- Checks: `source\run-tests.ps1 "one sound output" "another sound output"`.

MIT license.
