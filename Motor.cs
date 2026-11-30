using Microsoft.Data.SqlClient;

// Punto de entrada unico del sistema: coordina SQL Server, la tabla Hash y el arbol AVL.
// La interfaz web (y las pruebas) solo usan esta clase.
public class Motor
{
    private const int CapacidadHash = 1000003;

    private BaseDatos bd;
    private TablaHash hash;
    private ArbolAVL arbol;
    private int altas;   // inserciones correctas desde que se inicio el motor
    private int bajas;   // eliminaciones correctas desde que se inicio el motor

    public Motor()
    {
        bd = new BaseDatos();
        hash = new TablaHash(CapacidadHash);
        arbol = new ArbolAVL();
        altas = 0;
        bajas = 0;
    }

    // Reconstruye la Hash y el AVL desde SQL Server. Devuelve cuantas personas se cargaron.
    public int Iniciar()
    {
        hash = new TablaHash(CapacidadHash);
        arbol = new ArbolAVL();
        bd.CargarEstructuras(hash, arbol, 0);
        return hash.Cantidad;
    }

    // ================= BUSQUEDAS =================

    // Busqueda exacta por DNI: tabla Hash, O(1) promedio
    public Persona? BuscarPorDNI(string dni)
    {
        return hash.Buscar(dni.Trim());
    }

    // Busqueda parcial o completa por "Paterno Materno Nombres": AVL, O(log n + m)
    public ResultadoBusqueda BuscarPorNombre(string texto, int limite)
    {
        return arbol.BuscarPorPrefijo(texto, limite);
    }

    // Busqueda general que usa la interfaz web.
    // dni:       si viene, se usa la tabla Hash (y los nombres solo filtran ese resultado)
    // apellidos: "Paterno Materno" completos o parciales
    // nombres:   nombres completos o parciales
    // modo:      "prefijo" (empieza con), "contiene" o "exacta"
    // despues:   DNI de la ultima persona de la pagina anterior (null = primera pagina)
    // indice:    devuelve que estructura se uso, para mostrarlo en la interfaz
    public ResultadoBusqueda Buscar(string dni, string apellidos, string nombres, string modo,
                                    string? despues, int limite, out string indice)
    {
        if (modo != "contiene" && modo != "exacta")
            modo = "prefijo";

        string filtroApellidos = ArbolAVL.Normalizar(apellidos);
        string filtroNombres = ArbolAVL.Normalizar(nombres);

        ResultadoBusqueda resultado =
            new ResultadoBusqueda(limite, filtroApellidos, filtroNombres, modo, despues);

        // 1. Con DNI: acceso directo por la tabla Hash
        if (dni.Length > 0)
        {
            indice = "Tabla Hash (DNI)";

            Persona? persona = hash.Buscar(dni);

            if (persona != null &&
                resultado.CoincideNombre(
                    ArbolAVL.Normalizar(persona.ApellidoPaterno + " " + persona.ApellidoMaterno),
                    ArbolAVL.Normalizar(persona.Nombres)))
            {
                resultado.TotalPersonas = 1;
                resultado.NombresEncontrados = 1;
                resultado.Ofrecer(persona);
            }

            return resultado;
        }

        // 2. Por nombre: arbol AVL
        string rango;

        if (filtroApellidos.Length > 0 && modo == "prefijo")
        {
            // Las claves que empiezan con esos apellidos estan juntas en el arbol
            rango = filtroApellidos;
            indice = "Árbol AVL · rango por prefijo";
        }
        else if (filtroApellidos.Length > 0 && modo == "exacta")
        {
            // Apellidos exactos: claves que empiezan con "PATERNO MATERNO "
            rango = filtroApellidos + " ";
            indice = "Árbol AVL · apellidos exactos";
        }
        else
        {
            // "contiene" o solo nombres: no hay orden que aprovechar, se recorre todo el arbol
            rango = "";
            indice = "Árbol AVL · recorrido completo";
        }

        arbol.Buscar(rango, resultado);
        return resultado;
    }

    // ================= INSERCION Y ELIMINACION =================

    // Insercion sincronizada: validar -> SQL Server -> Hash -> AVL
    public bool Insertar(string dni, string nombres, string paterno, string materno, out string mensaje)
    {
        dni = dni.Trim();

        // 1. Validar antes de tocar nada
        if (!TablaHash.DNIValido(dni))
        {
            mensaje = "El DNI debe tener exactamente 8 digitos.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(nombres) ||
            string.IsNullOrWhiteSpace(paterno) ||
            string.IsNullOrWhiteSpace(materno))
        {
            mensaje = "Nombres y apellidos son obligatorios.";
            return false;
        }

        // 2. Revisar en la Hash si el DNI ya existe (O(1), sin ir a SQL Server)
        if (hash.Buscar(dni) != null)
        {
            mensaje = "Ya existe una persona con DNI " + dni + ".";
            return false;
        }

        Persona persona = new Persona(dni, nombres.Trim(), paterno.Trim(), materno.Trim());

        // 3. Guardar PRIMERO en SQL Server: si falla, la memoria queda intacta
        try
        {
            bd.InsertarPersona(persona);
        }
        catch (SqlException ex)
        {
            mensaje = "Error de SQL Server: " + ex.Message;
            return false;
        }

        // 4. Solo si SQL Server la guardo, se agrega a la memoria (mismo objeto en ambas)
        hash.Insertar(persona);
        arbol.Insertar(persona);
        altas++;

        mensaje = "Persona insertada correctamente.";
        return true;
    }

    // Eliminacion sincronizada: buscar en Hash -> SQL Server -> Hash -> AVL
    public bool Eliminar(string dni, out string mensaje)
    {
        dni = dni.Trim();

        // 1. La Hash nos da la persona; necesitamos su nombre para ubicarla en el AVL
        Persona? persona = hash.Buscar(dni);

        if (persona == null)
        {
            mensaje = "No existe una persona con DNI " + dni + ".";
            return false;
        }

        // 2. Borrar PRIMERO en SQL Server
        try
        {
            if (!bd.EliminarPersona(dni))
            {
                mensaje = "El DNI no estaba en SQL Server: las estructuras estan desincronizadas.";
                return false;
            }
        }
        catch (SqlException ex)
        {
            mensaje = "Error de SQL Server: " + ex.Message;
            return false;
        }

        // 3. Borrar de la memoria
        hash.Eliminar(dni);
        arbol.Eliminar(persona);
        bajas++;

        mensaje = "Persona eliminada correctamente.";
        return true;
    }

    // ================= DATOS PARA LA INTERFAZ, PRUEBAS E INFORME =================

    public int CantidadPersonas { get { return hash.Cantidad; } }
    public int CapacidadTablaHash { get { return hash.Capacidad; } }
    public int NombresDistintos { get { return arbol.CantidadNodos; } }
    public int AlturaArbol { get { return arbol.Altura; } }
    public int Altas { get { return altas; } }
    public int Bajas { get { return bajas; } }
    public bool VerificarArbol() { return arbol.VerificarAVL(); }
    public void MostrarEstadisticasHash() { hash.MostrarEstadisticas(); }
    public string EstadisticasHash() { return hash.ObtenerEstadisticas(); }
    public long TamanoEnSqlServer() { return bd.TamanoTablaBytes(); }
}
