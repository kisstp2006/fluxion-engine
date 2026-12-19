@echo off
rem SPDX-License-Identifier: MIT OR Apache-2.0
rem Downloads Amazon Lumberyard Bistro into Bistro\ beside this script, for the Bistro sample: Bistro_v5_2.zip from
rem NVIDIA ORCA, about 850 MB, unpacked. A zip already saved is unpacked instead: the one given as the argument, or the
rem one in the Downloads folder, for which a fresh one is downloaded if it does not unpack. Paths are echoed in quotes
rem and no block holds one, so a folder named with ) or & reads as it is.
setlocal
set "PAGE=https://developer.nvidia.com/downloads/bistro"
set "ZIP_NAME=Bistro_v5_2.zip"
set "TARGET=%~dp0Bistro"
set "WORK=%~dp0Bistro.download"
set "UNPACKED=%~dp0Bistro.download\unpacked"
set "CURL=%SystemRoot%\System32\curl.exe"
set "TAR=%SystemRoot%\System32\tar.exe"
set "SAVED=%USERPROFILE%\Downloads\%ZIP_NAME%"
set "FROM_DOWNLOADS="

echo Amazon Lumberyard Bistro, by Amazon Lumberyard, under CC BY 4.0: https://creativecommons.org/licenses/by/4.0/
echo From NVIDIA ORCA: %PAGE%
if exist "%TARGET%\BistroExterior.fbx" goto :present
if not exist "%TAR%" goto :no_tar
set "ZIP=%~1"
if not defined ZIP if exist "%SAVED%" goto :saved
if not defined ZIP goto :download
if not exist "%ZIP%" goto :no_zip
echo Unpacking the zip given: "%ZIP%"
goto :unpack

:saved
set "ZIP=%SAVED%"
set "FROM_DOWNLOADS=1"
echo Unpacking the zip saved in the Downloads folder: "%ZIP%"
goto :unpack

:download
rem The page hands out a signed link to the zip that expires, and curl follows it.
if not exist "%CURL%" goto :no_curl
set "ZIP=%WORK%\%ZIP_NAME%"
set "FROM_DOWNLOADS="
if exist "%WORK%" rmdir /s /q "%WORK%"
mkdir "%WORK%" || goto :failed
echo Downloading %ZIP_NAME% from %PAGE%
"%CURL%" --fail --location --retry 3 --output "%ZIP%" "%PAGE%" || goto :by_hand
echo Unpacking the zip downloaded: "%ZIP%"

:unpack
if exist "%UNPACKED%" rmdir /s /q "%UNPACKED%"
mkdir "%UNPACKED%" || goto :failed
rem tar says itself why a zip does not unpack.
"%TAR%" -xf "%ZIP%" -C "%UNPACKED%" || goto :not_unpacked
if not exist "%UNPACKED%\Bistro_v5_2\BistroExterior.fbx" goto :not_unpacked
if exist "%TARGET%" rmdir /s /q "%TARGET%"
move "%UNPACKED%\Bistro_v5_2" "%TARGET%" >nul || goto :failed
rmdir /s /q "%WORK%"
echo Bistro is in "%TARGET%".
exit /b 0

:not_unpacked
echo "%ZIP%" did not unpack to Bistro_v5_2\BistroExterior.fbx. 1>&2
if not defined FROM_DOWNLOADS goto :failed
echo The zip in the Downloads folder is left as it is, and a fresh one is downloaded.
goto :download

:present
echo Bistro is already in "%TARGET%".
exit /b 0

:no_tar
echo "%TAR%" is not there, so no zip can be unpacked: Windows 10 has it from version 1803 on. 1>&2
exit /b 1

:no_curl
echo "%CURL%" is not there, so the zip cannot be downloaded: Windows 10 has it from version 1803 on. 1>&2
echo Download %ZIP_NAME% from %PAGE% in a browser, save it in the Downloads folder and run this again. 1>&2
goto :clean

:by_hand
rem Without a browser the link did not lead to the zip: the browser downloads it, and this script unpacks it.
start "" "%PAGE%"
echo The download did not go through, so the page is open in the browser. Save %ZIP_NAME% in the Downloads folder and run this again, or run it with the zip's path. 1>&2
goto :clean

:no_zip
echo "%ZIP%" is not there. 1>&2
goto :clean

:failed
echo Bistro could not be unpacked, and nothing was kept. 1>&2

:clean
if exist "%WORK%" rmdir /s /q "%WORK%"
exit /b 1
