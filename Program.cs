using System.Diagnostics;

// Las pruebas de pasos anteriores se conservan para la exposicion,
// asi que ocultamos el aviso de "funcion declarada pero no usada".
#pragma warning disable CS8321

// =====================================================================
//  MODO SERVIDOR (interfaz):  dotnet run -c Release
//  PRUEBA DEL MOTOR:          dotnet run -c Release -- prueba
//  PRUEBA DE ESTRES:          dotnet run -c Release -- estres
//  LIMPIAR DATOS DE PRUEBA:   dotnet run -c Release -- limpiar
// =====================================================================
if (args.Length > 0 && args[0] == "prueba")
{
    PruebaMotor();
    return;
}

if (args.Length > 0 && args[0] == "estres")
{
    PruebaEstres.Ejecutar();
    return;
}

if (args.Length > 0 && args[0] == "limpiar")
{
    PruebaEstres.Limpiar();
    return;
}

// ===================== SERVIDOR WEB: API + INTERFAZ =====================

Motor motorWeb = new Motor();

// Las estructuras no admiten dos operaciones al mismo tiempo.
// Con 'lock' las peticiones del navegador se atienden de una en una.
object candado = new object();

Console.WriteLine("Cargando estructuras desde SQL Server...");
Stopwatch cronometroCarga = Stopwatch.StartNew();
int totalCargadas = motorWeb.Iniciar();
cronometroCarga.Stop();
Console.WriteLine("Cargadas " + totalCargadas + " personas en " + cronometroCarga.ElapsedMilliseconds +
                  " ms | Nombres distintos: " + motorWeb.NombresDistintos +
                  " | Altura AVL: " + motorWeb.AlturaArbol);

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:8080");
WebApplication app = builder.Build();

app.UseDefaultFiles();   // al entrar a http://localhost:8080 se abre wwwroot/index.html
app.UseStaticFiles();    // sirve los archivos de la interfaz (html, css, js) desde wwwroot

// ---------- GET /api/estado : metricas que muestra la interfaz ----------
app.MapGet("/api/estado", () =>
{
    long bytes = motorWeb.TamanoEnSqlServer(); // consulta a SQL Server, no toca las estructuras

    lock (candado)
    {
        return Results.Json(new
        {
            activos = motorWeb.CantidadPersonas,
            cubetas = motorWeb.CapacidadTablaHash,
            alturaAvl = motorWeb.AlturaArbol,
            altas = motorWeb.Altas,
            bajas = motorWeb.Bajas,
            bytes = bytes
        });
    }
});

// ---------- GET /api/buscar : por DNI, por apellidos/nombres o combinada ----------
app.MapGet("/api/buscar", (HttpRequest request) =>
{
    string dni = Texto(request.Query["dni"]);
    string apellidos = Texto(request.Query["apellidos"]);
    string nombres = Texto(request.Query["nombres"]);
    string modo = Texto(request.Query["modo"]);
    string despues = Texto(request.Query["despues"]);

    if (dni.Length > 0 && !TablaHash.DNIValido(dni))
        return Results.Json(new { error = "El DNI debe tener 8 dígitos." }, statusCode: 400);

    if (dni.Length == 0 && apellidos.Length == 0 && nombres.Length == 0)
        return Results.Json(new { error = "Ingresa un DNI, apellidos o nombres." }, statusCode: 400);

    lock (candado)
    {
        // Si la persona que marcaba la pagina anterior ya no existe, la interfaz reinicia la busqueda
        if (despues.Length > 0 && motorWeb.BuscarPorDNI(despues) == null)
            return Results.Json(new { error = "La página anterior ya no es válida." }, statusCode: 400);

        Stopwatch cronometro = Stopwatch.StartNew();
        ResultadoBusqueda r = motorWeb.Buscar(dni, apellidos, nombres, modo,
                                              despues.Length > 0 ? despues : null, 30, out string indice);
        cronometro.Stop();

        object[] registros = new object[r.Cantidad];
        for (int i = 0; i < r.Cantidad; i++)
            registros[i] = ARegistro(r.Personas[i]);

        return Results.Json(new
        {
            registros = registros,
            hayMas = r.HayMas,
            indice = indice + " · " + r.TotalPersonas + " coincidencias",
            totalNs = cronometro.Elapsed.Ticks * 100   // 1 tick = 100 nanosegundos
        });
    }
});

// ---------- POST /api/registros : alta de una persona ----------
app.MapPost("/api/registros", async (HttpRequest request) =>
{
    IFormCollection formulario = await request.ReadFormAsync();

    string dni = Texto(formulario["dni"]);
    string apellidos = Texto(formulario["apellidos"]);
    string nombres = Texto(formulario["nombres"]);

    // La interfaz envia los dos apellidos juntos: el primero es el paterno y el resto el materno
    string[] partes = apellidos.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
    if (partes.Length < 2)
        return Results.Json(new { error = "Ingresa los dos apellidos (paterno y materno)." }, statusCode: 400);

    string paterno = partes[0].Trim();
    string materno = partes[1].Trim();

    lock (candado)
    {
        if (TablaHash.DNIValido(dni) && motorWeb.BuscarPorDNI(dni) != null)
            return Results.Json(new { error = "El DNI ya está registrado." }, statusCode: 409);

        if (!motorWeb.Insertar(dni, nombres, paterno, materno, out string mensaje))
            return Results.Json(new { error = mensaje }, statusCode: 400);

        return Results.Json(new { dni = dni, apellidos = paterno + " " + materno, nombres = nombres });
    }
});

// ---------- DELETE /api/registros?dni=... : baja de una persona ----------
app.MapDelete("/api/registros", (HttpRequest request) =>
{
    string dni = Texto(request.Query["dni"]);

    lock (candado)
    {
        if (motorWeb.BuscarPorDNI(dni) == null)
            return Results.Json(new { error = "Registro no encontrado." }, statusCode: 404);

        if (!motorWeb.Eliminar(dni, out string mensaje))
            return Results.Json(new { error = mensaje }, statusCode: 500);

        return Results.Json(new { ok = true });
    }
});

Console.WriteLine();
Console.WriteLine("Servidor listo. Abre http://localhost:8080 en el navegador.");
Console.WriteLine("Para detenerlo presiona Ctrl + C.");
app.Run();


// Convierte un valor recibido (puede venir vacio) en texto sin espacios a los lados
string Texto(string? valor)
{
    if (valor == null)
        return "";

    return valor.Trim();
}

// Convierte una Persona al formato que espera la interfaz: dni, apellidos, nombres
object ARegistro(Persona p)
{
    return new
    {
        dni = p.DNI,
        apellidos = p.ApellidoPaterno + " " + p.ApellidoMaterno,
        nombres = p.Nombres
    };
}


// ===================== PRUEBAS DE LOS PASOS ANTERIORES =====================

// ===== PASOS 8c + 8d + 9-10: BUSQUEDA PARCIAL, ELIMINACION Y MOTOR SINCRONIZADO =====
void PruebaMotor()
{
    Console.WriteLine("=== PRUEBA DEL MOTOR COMPLETO ===");
    Console.WriteLine();

    // ---------- A. Eliminacion en el AVL (solo memoria, arbol pequeno) ----------
    Console.WriteLine("A. Eliminacion en el AVL (arbol de 7 nodos):");
    ArbolAVL arbolPrueba = new ArbolAVL();
    string[] paternos = { "Castro", "Diaz", "Flores", "Garcia", "Lopez", "Perez", "Rojas" };
    Persona[] personas = new Persona[paternos.Length];

    for (int i = 0; i < paternos.Length; i++)
    {
        personas[i] = new Persona((10000001 + i).ToString(), "Ana", paternos[i], "Vega");
        arbolPrueba.Insertar(personas[i]);
    }

    int[] ordenBorrado = { 3, 0, 2, 1 }; // Garcia (raiz con 2 hijos), Castro, Flores, Diaz
    foreach (int i in ordenBorrado)
    {
        bool ok = arbolPrueba.Eliminar(personas[i]);
        Console.WriteLine("   Eliminar " + paternos[i] + ": " + ok +
                          " | Nodos: " + arbolPrueba.CantidadNodos +
                          " | Altura: " + arbolPrueba.Altura +
                          " | Rotaciones: " + arbolPrueba.Rotaciones +
                          " | AVL valido: " + arbolPrueba.VerificarAVL());
    }
    Console.WriteLine("   Arbol final:");
    arbolPrueba.MostrarArbol();
    Console.WriteLine();

    // ---------- B. Iniciar el motor ----------
    Motor motor = new Motor();
    BaseDatos bd = new BaseDatos(); // solo para verificar contra SQL Server

    Stopwatch cronometro = Stopwatch.StartNew();
    int cargadas = motor.Iniciar();
    cronometro.Stop();

    Console.WriteLine("B. Motor iniciado: " + cargadas + " personas en " + cronometro.ElapsedMilliseconds +
                      " ms | Nombres distintos: " + motor.NombresDistintos +
                      " | Altura AVL: " + motor.AlturaArbol);
    Console.WriteLine();

    // ---------- C. Busqueda por prefijo, comparada con SQL ----------
    Console.WriteLine("C. Busqueda por prefijo (AVL vs SQL):");
    motor.BuscarPorNombre("Castro", 10); // calentamiento, no se mide

    string[] busquedas = { "Garcia", "Garcia Lopez", "garcia lopez ma", "Gar", "R", "Zuniga" };
    foreach (string texto in busquedas)
    {
        Stopwatch c = Stopwatch.StartNew();
        ResultadoBusqueda r = motor.BuscarPorNombre(texto, 10);
        c.Stop();

        int enSql = bd.ContarPorPrefijo(texto);

        Console.WriteLine("   \"" + texto + "\": nombres " + r.NombresEncontrados +
                          " | personas AVL " + r.TotalPersonas +
                          " | SQL " + enSql + (r.TotalPersonas == enSql ? " (coincide)" : " (ERROR)") +
                          " | nodos visitados " + r.NodosVisitados +
                          " | " + c.Elapsed.TotalMilliseconds.ToString("F3") + " ms");
    }

    ResultadoBusqueda ejemplo = motor.BuscarPorNombre("Garcia Lopez", 10);
    Console.WriteLine("   Primeros resultados de \"Garcia Lopez\":");
    for (int i = 0; i < Math.Min(3, ejemplo.Cantidad); i++)
    {
        Persona p = ejemplo.Personas[i];
        Console.WriteLine("   - " + p.DNI + " " + p.ApellidoPaterno + " " + p.ApellidoMaterno + " " + p.Nombres);
    }
    Console.WriteLine();

    // ---------- D. Insercion sincronizada ----------
    Console.WriteLine("D. Insercion sincronizada (SQL -> Hash -> AVL):");
    string mensaje;

    Console.WriteLine("   1) Insertar 99999998 Zoila Zuniga Zapata (nombre nuevo): " +
                      motor.Insertar("99999998", "Zoila", "Zuniga", "Zapata", out mensaje) + " - " + mensaje);
    MostrarEstado(motor, bd, "99999998", "Zuniga Zapata");

    Console.WriteLine("   2) Insertar otra vez el DNI 99999998: " +
                      motor.Insertar("99999998", "Otro", "Nombre", "Cualquiera", out mensaje) + " - " + mensaje);

    Console.WriteLine("   3) Insertar DNI invalido 12AB: " +
                      motor.Insertar("12AB", "Ana", "Diaz", "Rojas", out mensaje) + " - " + mensaje);

    Console.WriteLine("   4) Insertar 99999997 Maria Ramirez Garcia (nombre que ya existe): " +
                      motor.Insertar("99999997", "Maria", "Ramirez", "Garcia", out mensaje) + " - " + mensaje);
    MostrarEstado(motor, bd, "99999997", "Ramirez Garcia Maria");
    Console.WriteLine();

    // ---------- E. Eliminacion sincronizada ----------
    Console.WriteLine("E. Eliminacion sincronizada (SQL -> Hash -> AVL):");

    Console.WriteLine("   1) Eliminar 99999997: " + motor.Eliminar("99999997", out mensaje) + " - " + mensaje);
    MostrarEstado(motor, bd, "99999997", "Ramirez Garcia Maria");

    Console.WriteLine("   2) Eliminar 99999998: " + motor.Eliminar("99999998", out mensaje) + " - " + mensaje);
    MostrarEstado(motor, bd, "99999998", "Zuniga Zapata");

    Console.WriteLine("   3) Eliminar otra vez 99999998: " + motor.Eliminar("99999998", out mensaje) + " - " + mensaje);
    Console.WriteLine();

    // ---------- F. Totales finales ----------
    int enSqlFinal = bd.ContarPersonas();
    Console.WriteLine("F. Totales finales: Motor " + motor.CantidadPersonas + " | SQL " + enSqlFinal +
                      (motor.CantidadPersonas == enSqlFinal ? " (coinciden)" : " (ERROR)"));
}

// Muestra si un DNI esta en Hash y en SQL, y cuantas personas devuelve el AVL para un nombre
void MostrarEstado(Motor motor, BaseDatos bd, string dni, string nombre)
{
    bool enHash = motor.BuscarPorDNI(dni) != null;
    bool enSql = bd.BuscarEnSql(dni) != null;
    int enAvl = motor.BuscarPorNombre(nombre, 1).TotalPersonas;

    Console.WriteLine("      Hash: " + (enHash ? "si" : "no") +
                      " | SQL: " + (enSql ? "si" : "no") +
                      " | AVL \"" + nombre + "\": " + enAvl +
                      " | Nombres distintos: " + motor.NombresDistintos +
                      " | AVL valido: " + motor.VerificarArbol());
}

// ===== PASO 8c: BUSQUEDA PARCIAL POR PREFIJO EN EL AVL =====
void PruebaBusquedaPrefijo()
{
    Console.WriteLine("=== PASO 8c: BUSQUEDA POR PREFIJO EN EL AVL ===");
    Console.WriteLine();

    BaseDatos bd = new BaseDatos();
    TablaHash hash = new TablaHash(1000003);
    ArbolAVL arbol = new ArbolAVL();

    Console.WriteLine("Cargando el millon desde SQL Server...");
    int leidos = bd.CargarEstructuras(hash, arbol, 0);
    Console.WriteLine("Cargados: " + leidos + " | Altura del AVL: " + arbol.Altura);
    Console.WriteLine();

    arbol.BuscarPorPrefijo("Castro", 10);

    string[] busquedas =
    {
        "Garcia", "Garcia Lopez", "garcia lopez maria", "Garcia Lopez Ma", "Gar", "R", "Zuniga"
    };

    foreach (string texto in busquedas)
    {
        Stopwatch cronometro = Stopwatch.StartNew();
        ResultadoBusqueda r = arbol.BuscarPorPrefijo(texto, 10);
        cronometro.Stop();

        int enSql = bd.ContarPorPrefijo(texto);

        Console.WriteLine("Busqueda: \"" + texto + "\"");
        Console.WriteLine("   Nombres distintos que coinciden: " + r.NombresEncontrados);
        Console.WriteLine("   Personas en el AVL:              " + r.TotalPersonas);
        Console.WriteLine("   Personas en SQL (verificacion):  " + enSql +
                          (r.TotalPersonas == enSql ? "  -> coincide" : "  -> ERROR"));
        Console.WriteLine("   Nodos visitados en el arbol:     " + r.NodosVisitados);
        Console.WriteLine("   Tiempo en el AVL:                " +
                          cronometro.Elapsed.TotalMilliseconds.ToString("F3") + " ms");

        int mostrar = Math.Min(3, r.Cantidad);
        for (int i = 0; i < mostrar; i++)
        {
            Persona p = r.Personas[i];
            Console.WriteLine("   - " + p.DNI + " " + p.ApellidoPaterno + " " +
                              p.ApellidoMaterno + " " + p.Nombres);
        }

        Console.WriteLine();
    }
}

// ===== PASO 8b: CARGA DEL MILLON EN HASH + AVL DESDE SQL SERVER =====
void PruebaCargaHashYAVL()
{
    Console.WriteLine("=== PASO 8b: CARGA COMPLETA EN HASH + AVL ===");
    Console.WriteLine();

    BaseDatos bd = new BaseDatos();

    int totalSql = bd.ContarPersonas();
    Console.WriteLine("Registros en SQL Server: " + totalSql);

    long memoriaAntes = GC.GetTotalMemory(true);
    Stopwatch cronometro = Stopwatch.StartNew();

    TablaHash hash = new TablaHash(1000003);
    ArbolAVL arbol = new ArbolAVL();
    int leidos = bd.CargarEstructuras(hash, arbol, 0);

    cronometro.Stop();
    long memoriaDespues = GC.GetTotalMemory(true);

    double memoriaMB = (memoriaDespues - memoriaAntes) / (1024.0 * 1024.0);
    double segundos = cronometro.ElapsedMilliseconds / 1000.0;

    Console.WriteLine();
    Console.WriteLine("1. Resultado de la carga:");
    Console.WriteLine("   Filas leidas de SQL:      " + leidos);
    Console.WriteLine("   Personas en la Hash:      " + hash.Cantidad);
    Console.WriteLine("   Personas en el AVL:       " + arbol.CantidadPersonas);
    Console.WriteLine("   Tiempo de carga:          " + cronometro.ElapsedMilliseconds +
                      " ms (" + segundos.ToString("F2") + " s)");
    Console.WriteLine("   Memoria usada aprox.:     " + memoriaMB.ToString("F1") + " MB");
    Console.WriteLine();

    bool cuadra = leidos == totalSql &&
                  hash.Cantidad == totalSql &&
                  arbol.CantidadPersonas == totalSql;
    Console.WriteLine("2. Comprobacion de totales: " +
        (cuadra ? "SQL, Hash y AVL coinciden (correcto)" : "ERROR: los totales no coinciden"));
    Console.WriteLine();

    Console.WriteLine("3. Estado del arbol AVL:");
    Console.WriteLine("   Nodos (nombres completos distintos): " + arbol.CantidadNodos);
    Console.WriteLine("   Altura:                              " + arbol.Altura);
    Console.WriteLine("   Rotaciones durante la carga:         " + arbol.Rotaciones);
    Console.WriteLine("   Es AVL valido:                       " + arbol.VerificarAVL());
    Console.WriteLine();

    Console.WriteLine("4. Sincronizacion Hash - AVL - SQL:");
    string? dni = bd.ObtenerDNIExtremo(true);
    Persona? persona = (dni == null) ? null : hash.Buscar(dni);

    if (persona == null)
    {
        Console.WriteLine("   ERROR: no se encontro la persona en la Hash");
        return;
    }

    MostrarPersona("   Persona tomada de la Hash", persona);

    Persona[] mismoNombre = arbol.BuscarExacto(persona.ApellidoPaterno,
                                               persona.ApellidoMaterno,
                                               persona.Nombres);
    int comparaciones = arbol.UltimasComparaciones;

    bool estaEnArbol = false;
    foreach (Persona p in mismoNombre)
    {
        if (ReferenceEquals(p, persona))
        {
            estaEnArbol = true;
            break;
        }
    }

    int enSql = bd.ContarPorNombre(persona.ApellidoPaterno, persona.ApellidoMaterno, persona.Nombres);

    Console.WriteLine("   Personas con ese nombre en el AVL: " + mismoNombre.Length +
                      " (comparaciones en el arbol: " + comparaciones + ")");
    Console.WriteLine("   Personas con ese nombre en SQL:    " + enSql);
    Console.WriteLine("   Es el mismo objeto en Hash y AVL:  " + estaEnArbol);
    Console.WriteLine("   Resultado: " +
        ((estaEnArbol && mismoNombre.Length == enSql) ? "sincronizados (correcto)" : "ERROR de sincronizacion"));
}

// ===== PASO 8a: ARBOL AVL - INSERCION, ROTACIONES Y BUSQUEDA EXACTA =====
void PruebaAVLBasica()
{
    Console.WriteLine("=== PASO 8a: ARBOL AVL (prueba pequena) ===");
    Console.WriteLine();

    Console.WriteLine("A. Insertar 7 apellidos en orden alfabetico:");
    ArbolAVL arbol = new ArbolAVL();
    string[] paternos = { "Castro", "Diaz", "Flores", "Garcia", "Lopez", "Perez", "Rojas" };

    for (int i = 0; i < paternos.Length; i++)
    {
        string dni = (10000001 + i).ToString();
        arbol.Insertar(new Persona(dni, "Ana", paternos[i], "Vega"));
    }

    Console.WriteLine("   Nodos: " + arbol.CantidadNodos + " | Altura: " + arbol.Altura +
                      " | Rotaciones: " + arbol.Rotaciones);
    Console.WriteLine("   (Un ABB sin balanceo tendria altura 7: seria una lista)");
    Console.WriteLine("   Arbol dibujado de lado (la raiz esta a la izquierda):");
    arbol.MostrarArbol();
    Console.WriteLine("   Es AVL valido: " + arbol.VerificarAVL());
    Console.WriteLine();

    Console.WriteLine("B. Insertar Perez, Castro, Lopez (caso izquierda-derecha):");
    ArbolAVL arbolDoble = new ArbolAVL();
    arbolDoble.Insertar(new Persona("20000001", "Luis", "Perez", "Rios"));
    arbolDoble.Insertar(new Persona("20000002", "Luis", "Castro", "Rios"));
    arbolDoble.Insertar(new Persona("20000003", "Luis", "Lopez", "Rios"));
    Console.WriteLine("   Altura: " + arbolDoble.Altura + " | Rotaciones: " + arbolDoble.Rotaciones);
    arbolDoble.MostrarArbol();
    Console.WriteLine("   Es AVL valido: " + arbolDoble.VerificarAVL());
    Console.WriteLine();

    Console.WriteLine("C. Insertar dos personas llamadas 'Maria Garcia Lopez' (DNI distintos):");
    arbol.Insertar(new Persona("30000001", "Maria", "Garcia", "Lopez"));
    arbol.Insertar(new Persona("30000002", "Maria", "Garcia", "Lopez"));
    Console.WriteLine("   Nodos: " + arbol.CantidadNodos + " | Personas: " + arbol.CantidadPersonas +
                      " | Altura: " + arbol.Altura);
    arbol.MostrarArbol();
    Console.WriteLine("   Es AVL valido: " + arbol.VerificarAVL());
    Console.WriteLine();

    Console.WriteLine("D. Buscar 'garcia lopez maria' (escrito en minusculas):");
    Persona[] resultado = arbol.BuscarExacto("garcia", "lopez", "maria");
    Console.WriteLine("   Encontradas: " + resultado.Length +
                      " | Comparaciones: " + arbol.UltimasComparaciones);
    foreach (Persona p in resultado)
    {
        Console.WriteLine("   - " + p.DNI + " " + p.Nombres + " " + p.ApellidoPaterno + " " + p.ApellidoMaterno);
    }
    Console.WriteLine();

    Console.WriteLine("E. Buscar un nombre que no existe ('Garcia Lopez Rosa'):");
    Persona[] vacio = arbol.BuscarExacto("Garcia", "Lopez", "Rosa");
    Console.WriteLine("   Encontradas: " + vacio.Length + " (debe ser 0)");
}

// ===== PASO 7b: METRICAS CON DNI ALEATORIOS (solo en memoria, sin SQL) =====
void PruebaHashAleatoria()
{
    Console.WriteLine("=== PASO 7b: TABLA HASH CON 1 000 000 DE DNI ALEATORIOS ===");
    Console.WriteLine();

    TablaHash hash = new TablaHash(1000003);

    // Semilla fija: cada ejecucion genera los mismos DNI
    Random aleatorio = new Random(12345);

    int generados = 0;
    Stopwatch cronometro = Stopwatch.StartNew();

    while (hash.Cantidad < 1000000)
    {
        string dni = aleatorio.Next(0, 100000000).ToString("D8");
        hash.Insertar(new Persona(dni, "Prueba", "Prueba", "Prueba"));
        generados++;
    }

    cronometro.Stop();

    Console.WriteLine("DNI generados:            " + generados);
    Console.WriteLine("Repetidos rechazados:     " + (generados - hash.Cantidad));
    Console.WriteLine("Tiempo de insercion:      " + cronometro.ElapsedMilliseconds + " ms");
    Console.WriteLine();

    hash.MostrarEstadisticas();
}

// ===== PASO 7: METRICAS DE COLISIONES Y FACTOR DE CARGA =====
void PruebaMetricasHash()
{
    Console.WriteLine("=== PASO 7: METRICAS DE LA TABLA HASH ===");
    Console.WriteLine();

    BaseDatos bd = new BaseDatos();
    TablaHash hash = new TablaHash(1000003);

    Stopwatch cronometro = Stopwatch.StartNew();
    int leidos = bd.CargarEnHash(hash, 0);
    cronometro.Stop();

    Console.WriteLine("Carga: " + leidos + " registros en " + cronometro.ElapsedMilliseconds + " ms");
    Console.WriteLine();

    hash.MostrarEstadisticas();
}

// ===== PASOS 5 Y 6: CARGA COMPLETA DEL MILLON DESDE SQL SERVER =====
void PruebaCargaCompleta()
{
    Console.WriteLine("=== PASOS 5 Y 6: CARGA COMPLETA EN LA TABLA HASH ===");
    Console.WriteLine();

    BaseDatos bd = new BaseDatos();

    int totalSql = bd.ContarPersonas();
    Console.WriteLine("Registros en SQL Server: " + totalSql);

    long memoriaAntes = GC.GetTotalMemory(true);
    Stopwatch cronometro = Stopwatch.StartNew();

    TablaHash hash = new TablaHash(1000003);
    int leidos = bd.CargarEnHash(hash, 0);

    cronometro.Stop();

    long memoriaDespues = GC.GetTotalMemory(true);
    double memoriaMB = (memoriaDespues - memoriaAntes) / (1024.0 * 1024.0);
    double segundos = cronometro.ElapsedMilliseconds / 1000.0;

    Console.WriteLine();
    Console.WriteLine("1. Resultado de la carga:");
    Console.WriteLine("   Filas leidas de SQL:        " + leidos);
    Console.WriteLine("   Elementos en la tabla Hash: " + hash.Cantidad);
    Console.WriteLine("   Tiempo de carga:            " + cronometro.ElapsedMilliseconds +
                      " ms (" + segundos.ToString("F2") + " s)");
    Console.WriteLine("   Memoria usada aprox.:       " + memoriaMB.ToString("F1") + " MB");
    Console.WriteLine();

    bool cuadra = (leidos == totalSql && hash.Cantidad == totalSql);
    Console.WriteLine("2. Comprobacion de totales: " +
        (cuadra ? "SQL, filas leidas y Hash coinciden (correcto)"
                : "ERROR: los totales no coinciden"));
    Console.WriteLine();

    Console.WriteLine("3. Busquedas de verificacion:");
    string?[] dnisPrueba = { bd.ObtenerDNIExtremo(true), bd.ObtenerDNIExtremo(false) };

    foreach (string? dni in dnisPrueba)
    {
        if (dni == null)
            continue;

        Persona? enHash = hash.Buscar(dni);
        Persona? enSql = bd.BuscarEnSql(dni);

        MostrarPersona("   Hash", enHash);
        MostrarPersona("   SQL ", enSql);

        if (enHash != null && enSql != null && MismaPersona(enHash, enSql))
            Console.WriteLine("   -> coinciden (correcto)");
        else
            Console.WriteLine("   -> ERROR: no coinciden");

        Console.WriteLine();
    }
}

// ===== PASO 4: INTEGRACION CON SQL SERVER (solo 10 registros) =====
void PruebaConexionSql()
{
    Console.WriteLine("=== PASO 4: INTEGRACION TABLA HASH + SQL SERVER ===");
    Console.WriteLine();

    BaseDatos bd = new BaseDatos();

    int totalSql = bd.ContarPersonas();
    Console.WriteLine("1. Registros en SQL Server: " + totalSql);
    Console.WriteLine();

    TablaHash hash = new TablaHash(1000003);
    int leidos = bd.CargarEnHash(hash, 10);
    Console.WriteLine("2. Carga de prueba:");
    Console.WriteLine("   Filas leidas de SQL: " + leidos);
    Console.WriteLine("   Elementos en la tabla Hash: " + hash.Cantidad);
    Console.WriteLine();

    string? dniMenor = bd.ObtenerDNIExtremo(true);
    if (dniMenor == null)
    {
        Console.WriteLine("ERROR: la tabla Personas esta vacia");
        return;
    }

    Console.WriteLine("3. DNI menor (" + dniMenor + "), deberia estar en ambos:");
    Persona? enHash = hash.Buscar(dniMenor);
    Persona? enSql = bd.BuscarEnSql(dniMenor);
    MostrarPersona("   Hash", enHash);
    MostrarPersona("   SQL ", enSql);

    if (enHash != null && enSql != null && MismaPersona(enHash, enSql))
        Console.WriteLine("   Resultado: los datos coinciden (correcto)");
    else
        Console.WriteLine("   Resultado: ERROR, los datos no coinciden");
    Console.WriteLine();

    string? dniMayor = bd.ObtenerDNIExtremo(false);
    if (dniMayor != null)
    {
        Console.WriteLine("4. DNI mayor (" + dniMayor + "), existe en SQL pero aun no se cargo:");
        MostrarPersona("   Hash", hash.Buscar(dniMayor));
        MostrarPersona("   SQL ", bd.BuscarEnSql(dniMayor));
    }
}

void MostrarPersona(string etiqueta, Persona? p)
{
    if (p == null)
        Console.WriteLine(etiqueta + ": no encontrada");
    else
        Console.WriteLine(etiqueta + ": " + p.DNI + " - " + p.Nombres + " " +
                          p.ApellidoPaterno + " " + p.ApellidoMaterno);
}

bool MismaPersona(Persona a, Persona b)
{
    return a.DNI == b.DNI &&
           a.Nombres == b.Nombres &&
           a.ApellidoPaterno == b.ApellidoPaterno &&
           a.ApellidoMaterno == b.ApellidoMaterno;
}

// ===== PASO 3: PRUEBA DE COLISIONES (capacidad 10) =====
void PruebaColisiones()
{
    Console.WriteLine("=== PRUEBA DE COLISIONES (capacidad 10) ===");
    Console.WriteLine();

    TablaHash hash = new TablaHash(10);

    Persona[] personas =
    {
        new Persona("00000013", "Ana",   "Torres",   "Vega"),
        new Persona("00000023", "Luis",  "Ramos",    "Diaz"),
        new Persona("00000033", "Rosa",  "Flores",   "Rios"),
        new Persona("12345675", "Jorge", "Castillo", "Mendoza")
    };

    Console.WriteLine("1. Posiciones calculadas por la funcion hash:");
    foreach (Persona p in personas)
        Console.WriteLine("   DNI " + p.DNI + " -> posicion " + hash.ObtenerPosicion(p.DNI));
    Console.WriteLine();

    Console.WriteLine("2. Insercion:");
    foreach (Persona p in personas)
        Console.WriteLine("   Insertar " + p.DNI + ": " + hash.Insertar(p));
    Console.WriteLine("   Total: " + hash.Cantidad);
    Console.WriteLine();

    Console.WriteLine("3. Listas enlazadas (posicion 3 tiene colision):");
    Console.Write("   "); hash.MostrarLista(3);
    Console.Write("   "); hash.MostrarLista(5);
    Console.Write("   "); hash.MostrarLista(0);
    Console.WriteLine();

    Console.WriteLine("4. Insertar DNI repetido 00000023:");
    Persona repetida = new Persona("00000023", "Otro", "Nombre", "Cualquiera");
    Console.WriteLine("   Resultado: " + hash.Insertar(repetida) + " (debe ser False)");
    Console.WriteLine("   Total: " + hash.Cantidad);
    Console.WriteLine();

    Console.WriteLine("5. Buscar 00000023 (esta en medio de la lista):");
    Persona? encontrada = hash.Buscar("00000023");
    if (encontrada != null)
        Console.WriteLine("   Encontrada: " + encontrada.Nombres + " " + encontrada.ApellidoPaterno);
    else
        Console.WriteLine("   No encontrada");
    Console.WriteLine();

    Console.WriteLine("6. Eliminar 00000023 (nodo del medio):");
    Console.WriteLine("   Resultado: " + hash.Eliminar("00000023"));
    Console.Write("   "); hash.MostrarLista(3);
    Console.WriteLine();

    Console.WriteLine("7. Eliminar 00000033 (primer nodo):");
    Console.WriteLine("   Resultado: " + hash.Eliminar("00000033"));
    Console.Write("   "); hash.MostrarLista(3);
    Console.WriteLine();

    Console.WriteLine("8. Buscar 00000023 despues de eliminarla:");
    Persona? eliminada = hash.Buscar("00000023");
    Console.WriteLine(eliminada == null ? "   No encontrada (correcto)" : "   ERROR: todavia existe");
    Console.WriteLine();

    Console.WriteLine("Total final: " + hash.Cantidad);
}
