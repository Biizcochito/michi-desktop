# Michi Desktop 🐱

Tu gatito compañero de teclado para Windows. Teclea contigo, sigue el cursor con la mirada y, cuando te tomas un descanso, se lame una patita y se queda dormido.

| Te acompaña | Se asea | Se duerme |
| :---: | :---: | :---: |
| <img src="docs/assets/awake.png" width="220" alt="Michi con su teclado"> | <img src="docs/assets/grooming.png" width="220" alt="Michi lamiéndose una patita"> | <img src="docs/assets/sleeping.png" width="220" alt="Michi durmiendo con unas Z flotantes"> |

## Descargar y abrir

1. Abre [Releases](https://github.com/Biizcochito/michi-desktop/releases/latest).
2. Descarga `Michi-desktop-win-x64.zip` y extrae su contenido.
3. Abre **Michi.exe**. Aparecerá cerca de la esquina inferior derecha.

Requiere **Windows 10 u 11 de 64 bits y .NET Framework 4.8**, incluido en Windows actualizados. No necesita instalación, permisos de administrador, Node, Python ni acceso a internet.

**Firma digital:** esta primera versión no tiene firma de editor. Control inteligente de aplicaciones puede bloquearla al no poder comprobar el publicador. La distribución mediante GitHub no elimina ese bloqueo; hace falta una firma aceptada por Windows para resolverlo manteniendo esa protección.

## Si Windows bloquea Michi

En Windows 11 puede aparecer el aviso **«Control inteligente de aplicaciones bloqueó una aplicación que podría no ser segura»** porque esta versión no tiene una firma de publicador reconocida. Pulsar **De acuerdo** solo cierra el aviso.

Si confías en esta descarga y decides ejecutar la versión sin firma, puedes desactivar **Control inteligente de aplicaciones**:

1. Abre **Inicio** y busca **Seguridad de Windows**.
2. Entra en **Control de aplicaciones y navegador**.
3. Abre **Configuración de Control inteligente de aplicaciones**.
4. Lee el aviso de Windows y, si aceptas el cambio, selecciona **Desactivado**.
5. Vuelve a abrir **Michi.exe**.

**Este cambio reduce la protección para todas las aplicaciones del equipo, no solo para Michi.** Control inteligente de aplicaciones no permite una excepción individual. No hace falta desactivar el antivirus Microsoft Defender ni su protección en tiempo real. La posibilidad de volver a activar el control depende de la versión de Windows y de las actualizaciones instaladas; revisa el aviso antes de confirmar.

Si la configuración no aparece o está administrada por tu organización, consulta con el administrador. Estos pasos corresponden específicamente al aviso de Control inteligente de aplicaciones.

Más información: [preguntas frecuentes de Microsoft sobre Control inteligente de aplicaciones](https://support.microsoft.com/en-gb/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions).

## Un compañero para tus descansos

- **Al escribir:** alterna las patitas y anima su pequeño teclado.
- **Al mover el mouse:** sigue el puntero con los ojos.
- **Tras 12 segundos sin actividad:** levanta una patita y se la lame. Repite el aseo a los 34 segundos.
- **A los 45 segundos:** le entra sueño y bosteza.
- **Al minuto:** se duerme, respira lentamente y aparecen unas Z flotantes.
- **Al volver a usar el teclado o el mouse:** despierta automáticamente.

La inactividad se calcula con la actividad de tu sesión de Windows, también cuando usas otros programas. Mover el mouse, hacer clic o usar la rueda cuenta como actividad. La pausa manual se mantiene hasta que tú lo despiertes.

## Controles

| Acción | Resultado |
| --- | --- |
| Arrastrar a Michi | Moverlo por el escritorio |
| Doble clic | Pausar o despertar manualmente |
| Clic derecho | Abrir opciones de tamaño, pelaje y comportamiento |
| Clic en el gatito junto al reloj | Abrir el menú, incluso si deja pasar los clics |

Tres pelajes: **vainilla, lavanda y medianoche**. Cuatro tamaños: **75 %, 100 %, 125 % y 150 %**. Puede mantenerse encima de otras ventanas o dejar pasar los clics. Busca su icono entre los iconos ocultos si Windows no lo muestra junto al reloj.

Conserva posición, tamaño, pelaje y la preferencia de mantenerse encima. Al volver a abrirlo, se restablecen la pausa y el paso de clics.

## Privacidad

Michi recibe notificaciones de pulsación mediante `WH_KEYBOARD_LL`, pero **no lee el contenido del evento**: no interpreta qué tecla pulsaste, no convierte teclas en letras y no captura texto, contraseñas ni portapapeles. No guarda pulsaciones ni incluye funciones de red.

Solo consulta la posición del cursor para orientar la mirada y el tiempo desde la última entrada de teclado o mouse para saber cuándo descansar. Al pausar manualmente, desinstala el hook de teclado.

Las preferencias se guardan en `%LOCALAPPDATA%/MichiDesktop/preferences.txt`. Para restablecerlas, cierra Michi y elimina ese archivo.

No recibe eventos en la pantalla de bloqueo ni en el escritorio seguro de UAC. Algunos programas y juegos con protección de entrada pueden impedir la detección. La ventana no cambia el foco del programa en el que estás escribiendo.

## Compilar desde el código

Descarga o clona el repositorio y haz doble clic en **Iniciar Michi.cmd**. La primera vez compila el ejecutable con el compilador incluido en Windows. También puedes hacerlo desde PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\dist\Michi.exe
```

Implementación en **C# y WPF**, sin paquetes externos. Los dibujos son vectores propios y escalan con la mascota.

## Pruebas

```powershell
# Transiciones de aseo, sueño, despertar y pausa; no genera entradas globales.
.\test.ps1

# Además verifica teclado real, cursor y renderizado en una sesión de escritorio.
.\test.ps1 -Integration
```

La prueba de integración envía tres pulsaciones sintéticas **F24**, sin texto. Ejecútala fuera de juegos o programas que tengan F24 asignado. Los resultados y capturas se guardan en `artifacts/`. GitHub Actions compila y ejecuta las pruebas de estados en cada cambio.

Para generar el ZIP portátil y su suma SHA-256:

```powershell
.\package.ps1
```

Consulta las novedades en [CHANGELOG.md](CHANGELOG.md).

## Referencias

[Notificaciones de teclado](https://learn.microsoft.com/en-us/windows/win32/winmsg/lowlevelkeyboardproc), [tiempo de inactividad de la sesión](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-getlastinputinfo) y [transparencia en WPF](https://learn.microsoft.com/en-us/dotnet/api/system.windows.window.allowstransparency).
