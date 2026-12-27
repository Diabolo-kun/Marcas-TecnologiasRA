# Marcas-TecnologiasRA

Repositorio de prácticas de realidad aumentada (RA) desarrollado con Unity y Vuforia. Incluye experimentos con marcadores, interacción sobre planos, solitario AR y un juego tipo arcade.

## Requisitos

- Unity `6000.3.6f1`.
- Módulo de compilación para Android.
- SDK y JDK compatibles con Unity.
- Vuforia Engine `11.4.4` o la versión incluida en el proyecto.
- Dispositivo Android o cámara compatible para probar las experiencias de realidad aumentada.

## Instalación

1. Clona el repositorio:

   ```bash
   git clone https://github.com/Diabolo-kun/Marcas-TecnologiasRA.git
   ```

2. Abre la carpeta del proyecto desde Unity Hub con Unity `6000.3.6f1`.
3. Espera a que Unity resuelva y cargue los paquetes definidos en `Packages/manifest.json`.
4. Abre una escena desde `Assets/Scenes`.

## Escenas

- `Escena1.unity`: práctica inicial de realidad aumentada.
- `Escena2.unity`: experiencia interactiva con elementos virtuales.
- `Escena3.unity`: práctica basada en plano o suelo.
- `Escena4_SolitarioAR.unity`: solitario desarrollado sobre un plano y con marcadores AR.
- `Escena5_BalatroPopAR.unity`: juego de cartas y globos controlado por marcadores y botones virtuales.

Las imágenes y bases de seguimiento utilizadas por Vuforia se encuentran en `Assets/StreamingAssets/Vuforia` y `Assets/Editor/Vuforia`.

## Ejecución

### Desde el editor

Selecciona una escena y pulsa **Play** en Unity. La edición de escenas debe realizarse con la cámara configurada correctamente; para mantener una ejecución estable se recomienda utilizar un entorno iluminado y enfocar los targets definidos en Vuforia.

### Compilación para Android

1. En Unity, abre **File > Build Profiles**.
2. Selecciona la plataforma Android.
3. Marca los permisos de cámara necesarios.
4. Configura la licencia de Vuforia si el proyecto lo requiere.
5. Selecciona la escena en **Build Settings > Scenes in Build** y genera el APK.

## Contenido del proyecto

- `Assets/Scenes`: escenas de las prácticas.
- `Assets/Resources`: prefabs, animaciones, datos de cartas y recursos compartidos.
- `Assets/Scripts/Practica4`: lógica del solitario en realidad aumentada.
- `Assets/Scripts/Practica5`: lógica del juego Balatro Pop AR.
- `Assets/Editor`: herramientas de creación y configuración de las escenas.
- `Assets/StreamingAssets/Vuforia`: bases de datos de targets e imágenes.
- `Assets/Pruebas`: prefabs y utilidades de pruebas.

## Uso de Vuforia

Cada escena puede requerir su propia imagen objetivo o base de datos. Comprueba que los targets usados estén habilitados y que la licencia Vuforia esté configurada en `Assets/Resources/VuforiaConfiguration.asset`.
