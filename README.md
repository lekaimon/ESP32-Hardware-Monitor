# Monitor de hardware con ESP32 e ILI9341

Monitor de PC para Windows 11 y ESP32 WROVER. La aplicación lee CPU y GPU mediante LibreHardwareMonitorLib, obtiene la RAM desde Windows y envía un paquete por USB serie cada segundo. La pantalla actualiza solo los campos y las partes de las barras que cambian.

## Contenido

```text
ESP32-Hardware-Monitor/
├── app/                         Aplicación Windows publicada y sus DLL
├── firmware/
│   └── sketch_monitor_sin_parpadeo/
│       └── sketch_monitor_sin_parpadeo.ino
├── src/
│   ├── LibreHardwareMonitor.ESP32/  Código de la aplicación C#
│   └── LibreHardwareMonitorLib/    Biblioteca fuente de LibreHardwareMonitor
└── README.md
```

La aplicación publicada está preparada para Windows x64 y requiere **.NET Desktop Runtime 10 x64**. No requiere Python, CSV ni abrir otra interfaz de LibreHardwareMonitor. Para usar la carpeta `app` no hace falta el SDK.

## Conexiones

Se conservan los pines del sketch original. La tabla utiliza números GPIO del ESP32, no números de posición física del conector.

| ILI9341 | ESP32 WROVER |
| --- | --- |
| SCK / CLK | GPIO 18 |
| MOSI / SDI | GPIO 23 |
| MISO / SDO | GPIO 19 |
| CS / TFT_CS | GPIO 14 |
| DC / D_C | GPIO 27 |
| RST / RESET | GPIO 26 |
| GND | GND |
| VCC y LED / BL | Según la alimentación especificada por el módulo TFT |

El sketch mantiene `TOUCH_CS` en GPIO 25 a nivel alto. El táctil permanece desactivado. Si tu módulo incluye controlador táctil con CS separado, conecta ese CS a GPIO 25.

Usa señales lógicas de 3,3 V para el ESP32. Comprueba los requisitos de VCC y de la luz de fondo de tu módulo antes de conectarlos. Comparte GND entre el ESP32 y la pantalla. La comunicación con el PC utiliza el cable USB de datos de la placa ESP32.

## 1. Cargar el sketch

1. Instala Arduino IDE y el paquete de placas **esp32** de Espressif Systems.
2. Desde el gestor de bibliotecas instala **Adafruit GFX Library** y **Adafruit ILI9341**, junto con sus dependencias.
3. Abre `firmware/sketch_monitor_sin_parpadeo/sketch_monitor_sin_parpadeo.ino`.
4. Selecciona la placa correspondiente a tu WROVER y su puerto USB. Compila y sube el sketch.
5. La pantalla mostrará el panel en espera de datos.

## 2. Ejecutar el monitor

1. Conecta el ESP32 por USB y cierra el monitor serie de Arduino para liberar el puerto.
2. Abre `app/HardwareMonitorESP32.exe` y acepta el aviso de administrador. Mantén las DLL de `app` junto al ejecutable.
3. Selecciona el puerto COM de la placa. Pulsa **Actualizar** si acaba de conectarla.
4. Pulsa **Conectar**. La velocidad es 115200 baudios. Si el puerto se desconecta, la aplicación intenta recuperarlo.
5. Comprueba que la pantalla indique ONLINE y que cambien las métricas.

**Sensores** muestra las lecturas e identificadores detectados. Si una lectura obligatoria no está disponible, el programa omite el paquete completo. Comprueba los permisos y la disponibilidad de sensores. La pantalla indica OFFLINE tras cinco segundos sin recibir datos y puede conservar las últimas cifras.

## Protocolo

Una línea ASCII terminada en LF, con diez campos separados por comas

```text
M,45.00,62.00,4200.00,75.00,58.00,2100.00,48.00,15.40,32.00
```

| Campo | Métrica |
| --- | --- |
| 1 | Identificador M |
| 2 | CPU utilización (%) |
| 3 | CPU temperatura (°C) |
| 4 | CPU frecuencia media de núcleos (MHz) |
| 5 | GPU Core carga (%) |
| 6 | GPU Core temperatura (°C) |
| 7 | GPU Core frecuencia (MHz) |
| 8 | RAM utilizada (%) |
| 9 | RAM utilizada (GiB) |
| 10 | RAM física utilizable (GiB) |

Los decimales usan punto independientemente del idioma de Windows. La carga GPU procede de `GPU Core` de LibreHardwareMonitor y su equivalencia con la utilización global de Windows sigue pendiente de verificar. La RAM se obtiene mediante la API de memoria de Windows.

## Compilar o diagnosticar

Para modificar el programa instala el SDK indicado en `global.json` y ejecuta desde la raíz del repositorio

```powershell
dotnet publish .\src\LibreHardwareMonitor.ESP32\LibreHardwareMonitor.ESP32.csproj -c Release -p:Esp32Build=true -p:Platform=x64 -p:GeneratePackageOnBuild=false -o .\app
```

Prueba el formato sin abrir el puerto

```powershell
dotnet .\app\HardwareMonitorESP32.dll --self-test
```

Para enumerar sensores, abre PowerShell como administrador y ejecuta

```powershell
dotnet .\app\HardwareMonitorESP32.dll --diagnose
```

El diagnóstico no transmite datos. Se verificaron la compilación, el formato del paquete y la detección de la RX 9070. En el diagnóstico disponible faltaron temperatura y relojes de CPU. Queda pendiente verificarlos con permisos de administrador y probar físicamente la comunicación serie.

La selección de sensores y el formato están en `src/LibreHardwareMonitor.ESP32/Telemetry.cs`. La interfaz y el envío están en `MonitorForm.cs`.

## Licencias

La biblioteca procede de [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor). Se conserva su licencia MPL 2.0 en `LICENSE` y los avisos de terceros en `THIRD-PARTY-NOTICES.txt`.
