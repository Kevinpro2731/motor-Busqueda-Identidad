# Motor de Búsqueda Nacional de Identidad (DNI + Nombres)

Proyecto de la Unidad III del curso **Organización de Archivos** — Universidad Nacional de Trujillo, Escuela Profesional de Informática.
Docente: Mg. Max Castro Rodríguez.

Prototipo de un motor de búsqueda para un padrón de identidad (escenario RENIEC, 35 millones de personas), probado con **1 000 000 de registros ficticios**.

- **Búsqueda por DNI exacto** → tabla Hash propia (función `DNI mod 1 000 003`, colisiones por encadenamiento con listas enlazadas).
- **Búsqueda por apellidos y nombres, completa o parcial** → árbol AVL propio (clave `PATERNO MATERNO NOMBRES`, un nodo por nombre con la lista de personas).
- **Almacenamiento permanente** → SQL Server. Al iniciar, una sola lectura reconstruye la Hash y el AVL.
- **Inserción y eliminación sincronizadas** → SQL Server primero, memoria después.
- **Interfaz web** + API HTTP en ASP.NET Core.

No se usan `Dictionary`, `HashSet` ni índices de SQL para el trabajo principal: la Hash y el AVL están implementados a mano en C#.

## Estructura

| Archivo | Qué hace |
| --- | --- |
| `Persona.cs` | Ficha de una persona (DNI, nombres, apellidos). |
| `TablaHash.cs` | Tabla Hash propia: función hash, encadenamiento, insertar, buscar, eliminar, métricas. |
| `ArbolAVL.cs` | Árbol AVL propio: rotaciones, búsqueda exacta y por prefijo, eliminación, verificación. |
| `ResultadoBusqueda.cs` | Página de resultados y filtros (empieza con / contiene / exacta). |
| `BaseDatos.cs` | Acceso a SQL Server (carga con `SqlDataReader`, insertar, eliminar). |
| `Motor.cs` | Coordina SQL Server, Hash y AVL. Es lo único que usan la interfaz y las pruebas. |
| `Program.cs` | Servidor web (API + interfaz) y pruebas de cada etapa. |
| `PruebaEstres.cs` | Prueba de estrés pedida en el proyecto. |
| `wwwroot/` | Interfaz web (`index.html`, `app.css`, `app.js`). |
| `sql/crear_base.sql` | Crea la base `MotorDNI` y la tabla `Personas`. |

## Requisitos

- Windows con .NET SDK 8
- SQL Server (instancia local predeterminada) con la base `MotorDNI` y la tabla `Personas` cargada
- Cadena de conexión (en `BaseDatos.cs`): `Server=localhost;Database=MotorDNI;Integrated Security=True;TrustServerCertificate=True;`

## Cómo ejecutar

Desde la carpeta del proyecto:

| Comando | Qué hace |
| --- | --- |
| `dotnet run -c Release` | Carga los datos y abre la interfaz en http://localhost:8080 |
| `dotnet run -c Release -- prueba` | Prueba rápida del motor por consola |
| `dotnet run -c Release -- estres` | Prueba de estrés completa; guarda `resultados_estres.txt` |
| `dotnet run -c Release -- limpiar` | Borra datos de prueba si la prueba de estrés se interrumpió |

## Resultados (prueba de estrés, 29/11/2026)

Equipo: Intel Core i3-8130U, 8 GB RAM, SSD, Windows 10, .NET 8 (Release), SQL Server 2025.
1 000 000 de registros iniciales + 300 000 inserciones.

| Operación | Promedio | Peor caso |
| --- | --- | --- |
| Búsqueda por DNI (Hash), 1 000 búsquedas | 0,39 µs | 0,90 µs |
| Misma búsqueda en SQL Server (comparación) | 1 000,67 µs | 366 561 µs |
| Búsqueda por nombre (AVL), 500 búsquedas | 212,87 µs | 2 091,10 µs |
| Búsqueda por apellido en SQL Server con `LIKE` (comparación) | 471 657 µs | 589 757 µs |
| Inserción sincronizada (incluye SQL Server) | 725,19 µs | 507 760 µs |
| Eliminación sincronizada (incluye SQL Server) | 915,22 µs | 12 051 µs |

Tabla Hash con 1 300 000 elementos (factor de carga 1,3): 1,27 comparaciones promedio por búsqueda, lista más larga de 6 nodos.
Árbol AVL: altura 16 con 8 000 nombres distintos.

## Equipo

- Julca Davila Ricky
- Silvestre Ferrer Jeffran
- Benites Alejandria Cesar Leandro
- Burgos Mendoza Cristian Albert
- Castillo Cisneros Kiara Marley
- Carranza Vargas Kevin Alexis
