@echo off
chcp 65001 >nul
cd /d "%~dp0"

set JAVA_HOME=C:\Users\沈煜科\.jdks\jbr-17.0.14
set DB_PASSWORD=Zombie@2026
set JWT_SECRET=zombie-forest-vr-dev-secret-key-do-not-use-in-prod-2026

echo ============================================
echo  尸潮森林 VR - 后端服务
echo  内存限制: -Xmx256m (SerialGC)
echo  监听: http://0.0.0.0:8080
echo ============================================
echo.

if not exist "target\zombie-server.jar" (
    echo [错误] 未找到 target\zombie-server.jar
    echo 请先执行: mvn package -DskipTests
    pause
    exit /b 1
)

"%JAVA_HOME%\bin\java.exe" -Xmx256m -XX:+UseSerialGC -Dfile.encoding=UTF-8 -jar target\zombie-server.jar --server.port=8080

pause
