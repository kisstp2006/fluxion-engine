@echo off
rem SPDX-License-Identifier: MIT OR Apache-2.0
rem Downloads Crytek Sponza into Sponza\ beside this script, for the Sponza sample: a sparse, blob-less clone of
rem KhronosGroup/glTF-Sample-Assets that holds only Models/Sponza, moved into place. It needs git. Paths are echoed in
rem quotes and no block holds one, so a folder named with ) or & reads as it is.
setlocal
set "SOURCE=https://github.com/KhronosGroup/glTF-Sample-Assets.git"
set "TARGET=%~dp0Sponza"
set "CLONE=%~dp0Sponza.download"

echo Crytek Sponza, (c) 2016 Crytek, under the CRYENGINE Limited License Agreement: https://www.cryengine.com/ce-terms
echo From KhronosGroup/glTF-Sample-Assets, whose LICENSE.md for it says so: %SOURCE%
if exist "%TARGET%\glTF\Sponza.gltf" goto :present
where git >nul 2>nul || goto :no_git
if exist "%CLONE%" rmdir /s /q "%CLONE%"
git clone --depth 1 --filter=blob:none --sparse "%SOURCE%" "%CLONE%" || goto :failed
git -C "%CLONE%" sparse-checkout set Models/Sponza || goto :failed
if not exist "%CLONE%\Models\Sponza\glTF\Sponza.gltf" goto :failed
if exist "%TARGET%" rmdir /s /q "%TARGET%"
move "%CLONE%\Models\Sponza" "%TARGET%" >nul || goto :failed
rmdir /s /q "%CLONE%"
echo Sponza is in "%TARGET%".
exit /b 0

:present
echo Sponza is already in "%TARGET%".
exit /b 0

:no_git
echo git is not installed: install Git for Windows from https://git-scm.com and run this again. 1>&2
exit /b 1

:failed
echo Sponza could not be downloaded, and nothing was kept. Check the connection and run this again. 1>&2
if exist "%CLONE%" rmdir /s /q "%CLONE%"
exit /b 1
