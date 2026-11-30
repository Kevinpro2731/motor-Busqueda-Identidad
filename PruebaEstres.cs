using System.Diagnostics;
using System.Text;

// Prueba de estres pedida en el proyecto (Unidad III):
//   1. Carga inicial de 1 000 000 de registros desde SQL Server
//   2. 300 000 inserciones sincronizadas (SQL Server -> Hash -> AVL)
//   3. 1 000 busquedas aleatorias por DNI (tabla Hash), comparadas con SQL Server
//   4. 500 busquedas por nombres (arbol AVL), comparadas con SQL Server
//   5. 1 000 eliminaciones sincronizadas
//   6. Limpieza: SQL Server vuelve al millon original
// Reporta promedio, mediana, percentil 99 y peor caso, y guarda todo en resultados_estres.txt
public static class PruebaEstres
{
    private const int TotalInserciones = 300000;
    private const int TotalBusquedasDNI = 1000;
    private const int TotalBusquedasNombre = 500;
    private const int TotalEliminaciones = 1000;

    // Mismas listas que se usaron para generar el millon de registros
    private static readonly string[] Nombres =
    {
        "Juan", "Pedro", "Luis", "Carlos", "Miguel", "Jose", "Diego", "Andres", "Fernando", "Jorge",
        "Maria", "Ana", "Lucia", "Carmen", "Sofia", "Valeria", "Camila", "Daniela", "Rosa", "Elena"
    };

    private static readonly string[] Apellidos =
    {
        "Garcia", "Rodriguez", "Perez", "Lopez", "Torres", "Ramirez", "Flores", "Castillo", "Vargas", "Sanchez",
        "Gonzales", "Diaz", "Reyes", "Rojas", "Cruz", "Mendoza", "Herrera", "Medina", "Castro", "Chavez"
    };

    // Todo lo que se escribe en pantalla tambien se guarda para el archivo de resultados
    private static StringBuilder informe = new StringBuilder();

    private static void Escribir(string linea)
    {
        Console.WriteLine(linea);
        informe.AppendLine(linea);
    }

    // Convierte ticks del cronometro a microsegundos (us)
    private static string Micro(double ticks)
    {
        double microsegundos = ticks * 1000000.0 / Stopwatch.Frequency;
        return microsegundos.ToString("F2") + " us";
    }

    private static string MB(long bytes)
    {
        return (bytes / (1024.0 * 1024.0)).ToString("F1") + " MB";
    }

    // Escribe promedio, mediana, percentil 99 y peor caso de una lista de tiempos
    private static void Resumen(string titulo, long[] tiempos, int cantidad)
    {
        if (cantidad == 0)
        {
            Escribir("   " + titulo + ": sin datos");
            return;
        }

        // Copia ordenada solo para calcular mediana y percentil (no forma parte del motor)
        long[] ordenados = new long[cantidad];
        Array.Copy(tiempos, ordenados, cantidad);
        Array.Sort(ordenados);

        double suma = 0;
        for (int i = 0; i < cantidad; i++)
            suma += ordenados[i];

        Escribir("   " + titulo + " (" + cantidad + " operaciones)");
        Escribir("      Promedio:      " + Micro(suma / cantidad));
        Escribir("      Mediana:       " + Micro(ordenados[cantidad / 2]));
        Escribir("      Percentil 99:  " + Micro(ordenados[(int)(cantidad * 0.99)]));
        Escribir("      Peor caso:     " + Micro(ordenados[cantidad - 1]));
    }

    // ===================================================================
    public static void Ejecutar()
    {
        informe.Clear();
        BaseDatos bd = new BaseDatos();
        Random aleatorio = new Random(2026); // semilla fija: la prueba se puede repetir igual

        Escribir("=== PRUEBA DE ESTRES DEL MOTOR DE IDENTIDAD ===");
        Escribir("Fecha: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
        Escribir("Equipo: Intel Core i3-8130U, 8 GB RAM, SSD, Windows 10 | .NET 8 Release | SQL Server 2025");
        Escribir("");

        // ---------- 0. Respaldo de los DNI originales ----------
        int totalInicial = bd.ContarPersonas();

        if (!bd.ExisteRespaldo())
        {
            Console.WriteLine("Creando respaldo de los DNI originales (tabla PersonasOriginales)...");
            bd.CrearRespaldo();
        }

        int totalRespaldo = bd.ContarRespaldo();

        if (totalInicial != totalRespaldo)
        {
            Escribir("ATENCION: SQL Server tiene " + totalInicial + " registros y el respaldo tiene " + totalRespaldo + ".");
            Escribir("Parece que quedaron datos de una prueba anterior que se interrumpio.");
            Escribir("Ejecuta primero:   dotnet run -c Release -- limpiar");
            return;
        }

        // ---------- 1. Carga inicial ----------
        Escribir("1. CARGA INICIAL DESDE SQL SERVER");

        Motor motor = new Motor();
        long memoriaAntes = GC.GetTotalMemory(true);

        Stopwatch reloj = Stopwatch.StartNew();
        int cargadas = motor.Iniciar();
        reloj.Stop();

        long memoriaCarga = GC.GetTotalMemory(true);

        Escribir("   Registros cargados:     " + cargadas);
        Escribir("   Tiempo de carga:        " + reloj.ElapsedMilliseconds + " ms");
        Escribir("   Memoria Hash + AVL:     " + MB(memoriaCarga - memoriaAntes));
        Escribir("   Nombres distintos:      " + motor.NombresDistintos + " | Altura AVL: " + motor.AlturaArbol);
        Escribir("");

        // ---------- 2. Inserciones ----------
        Escribir("2. " + TotalInserciones + " INSERCIONES SINCRONIZADAS (SQL Server -> Hash -> AVL)");
        Console.WriteLine("   Cada insercion espera a que SQL Server la guarde: puede tardar varios minutos.");
        Console.WriteLine("   No cierres la ventana. Si se interrumpe, ejecuta luego: dotnet run -c Release -- limpiar");

        string[] dnisInsertados = new string[TotalInserciones];
        long[] tiemposInsercion = new long[TotalInserciones];
        int insertadas = 0;
        int fallidas = 0;

        Stopwatch relojInserciones = Stopwatch.StartNew();

        while (insertadas < TotalInserciones)
        {
            // DNI aleatorio fuera del bloque correlativo; si ya existe se genera otro
            string dni = aleatorio.Next(1000000, 100000000).ToString("D8");
            if (motor.BuscarPorDNI(dni) != null)
                continue;

            string nombre = Nombres[aleatorio.Next(Nombres.Length)];
            string paterno = Apellidos[aleatorio.Next(Apellidos.Length)];
            string materno = Apellidos[aleatorio.Next(Apellidos.Length)];

            long inicio = Stopwatch.GetTimestamp();
            bool ok = motor.Insertar(dni, nombre, paterno, materno, out string mensaje);
            long fin = Stopwatch.GetTimestamp();

            if (!ok)
            {
                fallidas++;
                if (fallidas <= 5)
                    Escribir("   Fallo al insertar " + dni + ": " + mensaje);
                if (fallidas > 100)
                {
                    Escribir("   Demasiados fallos: se detiene la prueba.");
                    Escribir("   Ejecuta: dotnet run -c Release -- limpiar");
                    return;
                }
                continue;
            }

            tiemposInsercion[insertadas] = fin - inicio;
            dnisInsertados[insertadas] = dni;
            insertadas++;

            if (insertadas % 50000 == 0)
                Console.WriteLine("   ... " + insertadas + " insertadas (" +
                                  (relojInserciones.ElapsedMilliseconds / 1000) + " s)");
        }

        relojInserciones.Stop();
        long memoriaInserciones = GC.GetTotalMemory(true);

        Escribir("   Insertadas: " + insertadas + " | Fallidas: " + fallidas);
        Escribir("   Tiempo total: " + (relojInserciones.ElapsedMilliseconds / 1000.0).ToString("F1") + " s (" +
                 (insertadas / (relojInserciones.ElapsedMilliseconds / 1000.0)).ToString("F0") + " inserciones por segundo)");
        Resumen("Tiempo por insercion (incluye SQL Server)", tiemposInsercion, insertadas);
        Escribir("   Registros en memoria ahora: " + motor.CantidadPersonas);
        Escribir("   Memoria Hash + AVL ahora:   " + MB(memoriaInserciones - memoriaAntes));
        Escribir("   Nombres distintos: " + motor.NombresDistintos + " | Altura AVL: " + motor.AlturaArbol +
                 " | AVL valido: " + motor.VerificarArbol());
        Escribir("");
        Escribir("   " + motor.EstadisticasHash().Replace(Environment.NewLine, Environment.NewLine + "   ").TrimEnd());
        Escribir("");

        // ---------- 3. Busquedas por DNI ----------
        Escribir("3. " + TotalBusquedasDNI + " BUSQUEDAS ALEATORIAS POR DNI");

        // Calentamiento (no se mide): la primera llamada incluye compilacion JIT
        for (int i = 0; i < 100; i++)
            motor.BuscarPorDNI(dnisInsertados[i]);

        string[] dnisBuscados = new string[TotalBusquedasDNI];
        long[] tiemposDNI = new long[TotalBusquedasDNI];
        int encontrados = 0;

        for (int i = 0; i < TotalBusquedasDNI; i++)
        {
            // Mitad DNI del millon original (bloque correlativo), mitad insertados en esta prueba
            string dni;
            if (i % 2 == 0)
                dni = aleatorio.Next(0, 999008).ToString("D8");
            else
                dni = dnisInsertados[aleatorio.Next(insertadas)];

            dnisBuscados[i] = dni;

            long inicio = Stopwatch.GetTimestamp();
            Persona? persona = motor.BuscarPorDNI(dni);
            long fin = Stopwatch.GetTimestamp();

            tiemposDNI[i] = fin - inicio;
            if (persona != null)
                encontrados++;
        }

        Escribir("   Encontrados: " + encontrados + " de " + TotalBusquedasDNI);
        Resumen("Tabla Hash", tiemposDNI, TotalBusquedasDNI);

        // Comparacion: los mismos DNI buscados directamente en SQL Server (con su clave primaria)
        long[] tiemposDNISql = new long[TotalBusquedasDNI];
        for (int i = 0; i < TotalBusquedasDNI; i++)
        {
            long inicio = Stopwatch.GetTimestamp();
            bd.BuscarEnSql(dnisBuscados[i]);
            long fin = Stopwatch.GetTimestamp();
            tiemposDNISql[i] = fin - inicio;
        }
        Resumen("Comparacion: SQL Server (clave primaria)", tiemposDNISql, TotalBusquedasDNI);
        Escribir("");

        // ---------- 4. Busquedas por nombres ----------
        Escribir("4. " + TotalBusquedasNombre + " BUSQUEDAS POR NOMBRES (arbol AVL, paginas de 30 como la interfaz)");

        string[] tipos =
        {
            "A) Nombre completo (Paterno Materno + Nombre)",
            "B) Dos apellidos (Paterno Materno)",
            "C) Apellido paterno",
            "D) Solo nombre (recorrido completo del arbol)"
        };

        // Calentamiento
        for (int i = 0; i < 20; i++)
            motor.Buscar("", "Castro", "", "prefijo", null, 30, out string _);

        long[][] tiemposPorTipo = new long[4][];
        int[] cantidadPorTipo = new int[4];
        long[] coincidenciasPorTipo = new long[4];
        long[] nodosPorTipo = new long[4];
        long[] tiemposNombre = new long[TotalBusquedasNombre];

        for (int t = 0; t < 4; t++)
            tiemposPorTipo[t] = new long[TotalBusquedasNombre];

        for (int i = 0; i < TotalBusquedasNombre; i++)
        {
            int tipo = i % 4;
            string paterno = Apellidos[aleatorio.Next(Apellidos.Length)];
            string materno = Apellidos[aleatorio.Next(Apellidos.Length)];
            string nombre = Nombres[aleatorio.Next(Nombres.Length)];

            string apellidosBusqueda = "";
            string nombresBusqueda = "";

            if (tipo == 0) { apellidosBusqueda = paterno + " " + materno; nombresBusqueda = nombre; }
            else if (tipo == 1) { apellidosBusqueda = paterno + " " + materno; }
            else if (tipo == 2) { apellidosBusqueda = paterno; }
            else { nombresBusqueda = nombre; }

            long inicio = Stopwatch.GetTimestamp();
            ResultadoBusqueda r = motor.Buscar("", apellidosBusqueda, nombresBusqueda, "prefijo", null, 30, out string _);
            long fin = Stopwatch.GetTimestamp();

            tiemposNombre[i] = fin - inicio;
            tiemposPorTipo[tipo][cantidadPorTipo[tipo]] = fin - inicio;
            cantidadPorTipo[tipo]++;
            coincidenciasPorTipo[tipo] += r.TotalPersonas;
            nodosPorTipo[tipo] += r.NodosVisitados;
        }

        Resumen("Todas las busquedas por nombre", tiemposNombre, TotalBusquedasNombre);

        for (int t = 0; t < 4; t++)
        {
            Resumen(tipos[t], tiemposPorTipo[t], cantidadPorTipo[t]);
            if (cantidadPorTipo[t] > 0)
                Escribir("      Coincidencias promedio: " + (coincidenciasPorTipo[t] / cantidadPorTipo[t]) +
                         " | Nodos visitados promedio: " + (nodosPorTipo[t] / cantidadPorTipo[t]));
        }

        // Comparacion: 20 busquedas de apellido paterno en SQL Server (LIKE, sin indice por nombre)
        const int BusquedasSql = 20;
        long[] tiemposNombreSql = new long[BusquedasSql];
        for (int i = 0; i < BusquedasSql; i++)
        {
            string paterno = Apellidos[aleatorio.Next(Apellidos.Length)];
            long inicio = Stopwatch.GetTimestamp();
            bd.ContarPorPrefijo(paterno);
            long fin = Stopwatch.GetTimestamp();
            tiemposNombreSql[i] = fin - inicio;
        }
        Resumen("Comparacion: SQL Server, apellido paterno con LIKE", tiemposNombreSql, BusquedasSql);
        Escribir("");

        // ---------- 5. Eliminaciones ----------
        Escribir("5. " + TotalEliminaciones + " ELIMINACIONES SINCRONIZADAS (SQL Server -> Hash -> AVL)");

        long[] tiemposEliminacion = new long[TotalEliminaciones];
        int eliminadas = 0;

        for (int i = 0; i < TotalEliminaciones; i++)
        {
            long inicio = Stopwatch.GetTimestamp();
            bool ok = motor.Eliminar(dnisInsertados[i], out string _);
            long fin = Stopwatch.GetTimestamp();

            if (ok)
            {
                tiemposEliminacion[eliminadas] = fin - inicio;
                eliminadas++;
            }
        }

        Escribir("   Eliminadas: " + eliminadas + " de " + TotalEliminaciones);
        Resumen("Tiempo por eliminacion (incluye SQL Server)", tiemposEliminacion, eliminadas);
        Escribir("   Registros activos al cierre: " + motor.CantidadPersonas);
        Escribir("   Nombres distintos: " + motor.NombresDistintos + " | Altura AVL: " + motor.AlturaArbol +
                 " | AVL valido: " + motor.VerificarArbol());
        Escribir("");

        // ---------- 6. Limpieza ----------
        Escribir("6. LIMPIEZA: SQL Server vuelve al millon original");
        int borradas = bd.RestaurarDesdeRespaldo();
        int totalFinal = bd.ContarPersonas();
        Escribir("   Filas de prueba borradas: " + borradas);
        Escribir("   Registros en SQL Server:  " + totalFinal +
                 (totalFinal == totalRespaldo ? " (igual que al inicio, correcto)" : " (ATENCION: distinto al inicio)"));

        // ---------- Guardar resultados ----------
        string archivo = Path.GetFullPath("resultados_estres.txt");
        File.WriteAllText(archivo, informe.ToString(), Encoding.UTF8);
        Console.WriteLine();
        Console.WriteLine("Resultados guardados en: " + archivo);
    }

    // Borra los registros que dejo una prueba interrumpida (todo lo que no sea del millon original)
    public static void Limpiar()
    {
        BaseDatos bd = new BaseDatos();

        if (!bd.ExisteRespaldo())
        {
            Console.WriteLine("No existe la tabla de respaldo: no hay nada que limpiar.");
            return;
        }

        int borradas = bd.RestaurarDesdeRespaldo();
        Console.WriteLine("Filas de prueba borradas: " + borradas);
        Console.WriteLine("Registros en SQL Server:  " + bd.ContarPersonas() +
                          " | En el respaldo: " + bd.ContarRespaldo());
    }
}
