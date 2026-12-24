@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "cc=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "opts=/nologo /warnaserror+ /codepage:65001 /optimize+ /platform:x64 /r:Microsoft.CSharp.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll"
set "src=Session.cs Port.cs Hardware.cs FlexTray.cs FlexSwitch.cs FlexIcon.cs Placement.cs Startup.cs AutoAccess.cs"

rem Generate the executable icon from the same drawing code as the tray icon.
if not exist "obj\" mkdir "obj"
"%cc%" %opts% /define:BUILD_ICON /out:obj\FlexIcon.exe /target:exe FlexIcon.cs
if errorlevel 1 exit /b 1
".\obj\FlexIcon.exe"
if errorlevel 1 exit /b 1

"%cc%" %opts% /out:Flex.exe /win32icon:obj\Flex.ico /target:winexe /win32manifest:FlexTray.manifest %src%
exit /b %errorlevel%
