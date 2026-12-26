# Zip menu for Windows

Adds a **Zip** submenu to the File Explorer right-click menu, just below Open and above WinRAR.

- **Zip here**: everything selected goes into one `.zip` in the same folder
- **Zip each item separately**: one `.zip` per item
- **Zip to...**: choose the name and location

## Install

1. On this page, choose **Code > Download ZIP**.
2. Extract the whole ZIP.
3. Double-click `install.cmd`. If Windows shows a security warning, choose **More info > Run anyway**.

No admin rights or WinRAR needed. It installs to `%USERPROFILE%\ZipMenu`; you can delete the download afterwards.

Requires Windows 10 (1803 or later) or Windows 11. The installer builds the small helper program from `ZipMenu.cs` using the compiler included with Windows.

On Windows 11 the entry normally sits under **Show more options**. The installer offers to turn on the full classic menu.

If a newly installed file type shows Zip lower in the menu, run `install.cmd` again.

## Uninstall

Run `uninstall.cmd` in `%USERPROFILE%\ZipMenu`, then delete that folder. The classic menu setting, if you turned it on, stays. To undo it:

```
reg delete "HKCU\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}" /f
```
