@echo off
rem SPDX-License-Identifier: BSD-3-Clause
rem Downloads Amazon Lumberyard Bistro into Bistro\ beside this script, for the Bistro sample: Bistro_v5_2.zip from
rem NVIDIA ORCA, about 850 MB, unpacked. A zip already saved is unpacked instead: the one given as the argument, or the
rem one in the Downloads folder.
setlocal
set "PAGE=https://developer.nvidia.com/downloads/bistro"
set "ZIP_NAME=Bistro_v5_2.zip"
set "TARGET=%~dp0Bistro"
set "WORK=%~dp0Bistro.download"
set "CURL=%SystemRoot%\System32\curl.exe"
set "TAR=%SystemRoot%\System32\tar.exe"

echo Amazon Lumberyard Bistro, by Amazon Lumberyard, under CC BY 4.0: https://creativecommons.org/licenses/by/4.0/
echo From NVIDIA ORCA: %PAGE%
if exist "%TARGET%\BistroExterior.fbx" (
    echo Bistro is already in %TARGET%.
    exit /b 0
)
if exist "%WORK%" rmdir /s /q "%WORK%"
mkdir "%WORK%" || goto :failed
set "ZIP=%~1"
if not defined ZIP if exist "%USERPROFILE%\Downloads\%ZIP_NAME%" set "ZIP=%USERPROFILE%\Downloads\%ZIP_NAME%"
if defined ZIP goto :unpack
rem The page hands out a signed link to the zip that expires, and curl follows it.
set "ZIP=%WORK%\%ZIP_NAME%"
echo Downloading %ZIP_NAME%...
"%CURL%" --fail --location --retry 3 --output "%ZIP%" "%PAGE%" || goto :by_hand

:unpack
if not exist "%ZIP%" goto :no_zip
echo Unpacking %ZIP%...
"%TAR%" -xf "%ZIP%" -C "%WORK%" || goto :failed
if not exist "%WORK%\Bistro_v5_2\BistroExterior.fbx" goto :failed
if exist "%TARGET%" rmdir /s /q "%TARGET%"
move "%WORK%\Bistro_v5_2" "%TARGET%" >nul || goto :failed
rmdir /s /q "%WORK%"
echo Bistro is in %TARGET%.
exit /b 0

:by_hand
rem Without a browser the link did not lead to the zip: the browser downloads it, and this script unpacks it.
start "" "%PAGE%"
echo The download did not go through, so the page is open in the browser. Save %ZIP_NAME% in the Downloads folder and run this again, or run it with the zip's path. 1>&2
goto :clean

:no_zip
echo %ZIP% is not there. 1>&2
goto :clean

:failed
echo Bistro could not be unpacked, and nothing was kept. 1>&2

:clean
if exist "%WORK%" rmdir /s /q "%WORK%"
exit /b 1
