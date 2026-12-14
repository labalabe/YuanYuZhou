@echo off
chcp 65001 >nul
setlocal

:: ============================================================
::  把本工程推送到 GitHub（走 SSH over 443）
::
::  用法：
::    push_github.bat <GitHub用户名> [仓库名]
::  例：
::    push_github.bat shenyuke ZombieForestVR
::
::  前置：已把 ~/.ssh/id_ed25519_github.pub 添加到 GitHub -> Settings -> SSH keys，
::        并在 GitHub 上建好同名空仓库。
:: ============================================================

if "%~1"=="" (
    echo 用法: push_github.bat ^<GitHub用户名^> [仓库名]
    pause
    exit /b 1
)
set "GH_USER=%~1"
set "GH_REPO=%~2"
if "%GH_REPO%"=="" set "GH_REPO=ZombieForestVR"

:: Git Bash 的 HOME 在本机被解析成乱码路径，显式指定，否则找不到 ~/.ssh
set "HOME=%USERPROFILE%"

cd /d "%~dp0"

echo [1/3] 验证 SSH 身份...
ssh -o IdentitiesOnly=yes -T git@github.com
if errorlevel 1 (
    echo.
    echo [错误] SSH 认证失败。请确认：
    echo        1) 公钥已添加到 https://github.com/settings/keys
    echo        2) 使用的是 Authentication Key（不是 Signing Key）
    pause
    exit /b 1
)

echo.
echo [2/3] 配置远端 %GH_USER%/%GH_REPO% ...
git remote remove origin >nul 2>&1
git remote add origin git@github.com:%GH_USER%/%GH_REPO%.git
git remote -v

echo.
echo [3/3] 推送 main 分支...
git push -u origin main
if errorlevel 1 (
    echo.
    echo [失败] 常见原因：仓库不存在、仓库名不一致、或仓库已有提交导致冲突。
    pause
    exit /b 1
)

echo.
echo [OK] 已推送：https://github.com/%GH_USER%/%GH_REPO%
pause
