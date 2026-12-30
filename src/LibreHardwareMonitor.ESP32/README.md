# Aplicación Windows

Este proyecto C# lee los sensores de la biblioteca contigua y envía el protocolo M por el puerto serie seleccionado.

Consulta la [guía principal](../../README.md) para conectar el ESP32, cargar el sketch, ejecutar la aplicación y compilarla.

- `Telemetry.cs` selecciona y valida las lecturas y construye el paquete.
- `MonitorForm.cs` contiene la interfaz y la comunicación serie.
- `Program.cs` inicia la aplicación y ofrece el diagnóstico y la prueba de formato.
