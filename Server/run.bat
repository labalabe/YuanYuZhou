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
echo  战绩榜网页: http://127.0.0.1:8080/
echo  局域网/手机访问: http://本机IP:8080/  (如 http://10.89.193.92:8080/)
echo  头显浏览器(USB): http://127.0.0.1:8080/ (需先运行 adb_reverse_backend.bat)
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
