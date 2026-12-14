@echo off
setlocal
cd /d "%~dp0"

set "MYSQL=C:\Program Files\MySQL\MySQL Server 9.4\bin\mysql.exe"

echo ============================================
echo  Zombie Forest VR - Database Init
echo ============================================
echo.

if not exist "%MYSQL%" (
    echo [ERROR] mysql.exe not found:
    echo   %MYSQL%
    echo Please edit this file and correct the MYSQL path.
    echo.
    pause
    exit /b 1
)

set /p "ROOTPWD=Enter MySQL root password (press Enter if none): "

set "PWDOPT="
if not "%ROOTPWD%"=="" set "PWDOPT=-p%ROOTPWD%"

echo.
echo [1/3] Testing connection ...
"%MYSQL%" -uroot %PWDOPT% -e "SELECT VERSION();" 2>&1
if errorlevel 1 (
    echo.
    echo [ERROR] Connection failed.
    echo   1. Wrong password
    echo   2. MySQL service not running
    echo   3. Root account is not 'root'
    echo.
    pause
    exit /b 1
)

echo.
echo [2/3] Creating database and tables ...
"%MYSQL%" -uroot %PWDOPT% --default-character-set=utf8mb4 < "%~dp0init.sql" 2>&1
if errorlevel 1 (
    echo.
    echo [ERROR] init.sql failed. See message above.
    echo.
    pause
    exit /b 1
)

echo.
echo [3/3] Verifying ...
"%MYSQL%" -uzombie_app -pZombie@2026 --default-character-set=utf8mb4 -e "USE zombie_forest; SHOW TABLES;"

echo.
echo ============================================
echo  Done. Expect 5 tables + 1 view above.
echo ============================================
echo.
pause
