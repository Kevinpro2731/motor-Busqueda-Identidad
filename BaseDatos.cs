using System.Data;
using Microsoft.Data.SqlClient;

public class BaseDatos
{
    private const string CadenaConexion =
        "Server=localhost;Database=MotorDNI;Integrated Security=True;TrustServerCertificate=True;";

    // Cuenta cuantas personas hay en SQL Server
    public int ContarPersonas()
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand("SELECT COUNT(*) FROM Personas", conexion);

        return Convert.ToInt32(comando.ExecuteScalar());
    }

    // Lee personas de SQL Server con SqlDataReader y las inserta directamente en la tabla Hash.
    // limite > 0: carga solo esa cantidad (para pruebas). limite = 0: carga todas.
    // Devuelve cuantas filas se leyeron.
    public int CargarEnHash(TablaHash hash, int limite)
    {
        string consulta;

        if (limite > 0)
            consulta = "SELECT TOP (@limite) DNI, Nombres, ApellidoPaterno, ApellidoMaterno " +
                       "FROM Personas ORDER BY DNI";
        else
            consulta = "SELECT DNI, Nombres, ApellidoPaterno, ApellidoMaterno FROM Personas";

        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(consulta, conexion);
        comando.CommandTimeout = 300; // 5 minutos de margen para la carga grande

        if (limite > 0)
            comando.Parameters.Add("@limite", SqlDbType.Int).Value = limite;

        using SqlDataReader lector = comando.ExecuteReader();

        int leidos = 0;

        // Se lee fila por fila: cada persona se crea una sola vez
        // y va directo a la tabla Hash, sin listas intermedias.
        while (lector.Read())
        {
            Persona persona = new Persona(
                lector.GetString(0),   // DNI
                lector.GetString(1),   // Nombres
                lector.GetString(2),   // ApellidoPaterno
                lector.GetString(3));  // ApellidoMaterno

            hash.Insertar(persona);
            leidos++;
        }

        return leidos;
    }

    // Lee personas de SQL Server UNA sola vez y las inserta en la Hash y en el AVL.
    // La misma instancia de Persona va a ambas estructuras: no se duplica en memoria.
    // limite > 0: carga solo esa cantidad (para pruebas). limite = 0: carga todas.
    // Devuelve cuantas filas se leyeron.
    public int CargarEstructuras(TablaHash hash, ArbolAVL arbol, int limite)
    {
        string consulta;

        if (limite > 0)
            consulta = "SELECT TOP (@limite) DNI, Nombres, ApellidoPaterno, ApellidoMaterno " +
                       "FROM Personas ORDER BY DNI";
        else
            consulta = "SELECT DNI, Nombres, ApellidoPaterno, ApellidoMaterno FROM Personas";

        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(consulta, conexion);
        comando.CommandTimeout = 300;

        if (limite > 0)
            comando.Parameters.Add("@limite", SqlDbType.Int).Value = limite;

        using SqlDataReader lector = comando.ExecuteReader();

        int leidos = 0;

        while (lector.Read())
        {
            Persona persona = new Persona(
                lector.GetString(0),   // DNI
                lector.GetString(1),   // Nombres
                lector.GetString(2),   // ApellidoPaterno
                lector.GetString(3));  // ApellidoMaterno

            // Solo entra al arbol si la Hash la acepto (DNI valido y no repetido).
            // Asi las dos estructuras siempre contienen las mismas personas.
            if (hash.Insertar(persona))
                arbol.Insertar(persona);

            leidos++;
        }

        return leidos;
    }

    // Inserta una persona en SQL Server. Lanza SqlException si falla (por ejemplo, DNI repetido).
    public void InsertarPersona(Persona persona)
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "INSERT INTO Personas (DNI, Nombres, ApellidoPaterno, ApellidoMaterno) " +
            "VALUES (@dni, @nombres, @paterno, @materno)", conexion);

        comando.Parameters.Add("@dni", SqlDbType.Char, 8).Value = persona.DNI;
        comando.Parameters.Add("@nombres", SqlDbType.NVarChar, 100).Value = persona.Nombres;
        comando.Parameters.Add("@paterno", SqlDbType.NVarChar, 60).Value = persona.ApellidoPaterno;
        comando.Parameters.Add("@materno", SqlDbType.NVarChar, 60).Value = persona.ApellidoMaterno;

        comando.ExecuteNonQuery();
    }

    // Elimina una persona de SQL Server. Devuelve true si se borro exactamente una fila.
    public bool EliminarPersona(string dni)
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand("DELETE FROM Personas WHERE DNI = @dni", conexion);
        comando.Parameters.Add("@dni", SqlDbType.Char, 8).Value = dni;

        int filas = comando.ExecuteNonQuery();
        return filas == 1;
    }

    // Tamano aproximado de la tabla Personas en SQL Server (datos + indice), en bytes.
    // Lo muestra la interfaz. Si no hay permiso para consultarlo, devuelve 0.
    public long TamanoTablaBytes()
    {
        try
        {
            using SqlConnection conexion = new SqlConnection(CadenaConexion);
            conexion.Open();

            using SqlCommand comando = new SqlCommand(
                "SELECT SUM(used_page_count) * 8192 FROM sys.dm_db_partition_stats " +
                "WHERE object_id = OBJECT_ID('Personas')", conexion);

            object? resultado = comando.ExecuteScalar();

            if (resultado == null || resultado == DBNull.Value)
                return 0;

            return Convert.ToInt64(resultado);
        }
        catch (SqlException)
        {
            return 0;
        }
    }

    // ===== Respaldo de los DNI originales (lo usa la prueba de estres) =====
    // La tabla PersonasOriginales guarda solo los DNI del millon inicial.
    // Asi, al terminar (o si la prueba se interrumpe), se borra todo lo que no este en ella.

    public bool ExisteRespaldo()
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT CASE WHEN OBJECT_ID('PersonasOriginales') IS NULL THEN 0 ELSE 1 END", conexion);

        return Convert.ToInt32(comando.ExecuteScalar()) == 1;
    }

    public void CrearRespaldo()
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT DNI INTO PersonasOriginales FROM Personas; " +
            "ALTER TABLE PersonasOriginales ADD CONSTRAINT PK_PersonasOriginales PRIMARY KEY (DNI);",
            conexion);

        comando.CommandTimeout = 300;
        comando.ExecuteNonQuery();
    }

    public int ContarRespaldo()
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand("SELECT COUNT(*) FROM PersonasOriginales", conexion);

        return Convert.ToInt32(comando.ExecuteScalar());
    }

    // Borra de Personas todo DNI que no sea del millon original. Devuelve cuantas filas borro.
    public int RestaurarDesdeRespaldo()
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "DELETE FROM Personas WHERE DNI NOT IN (SELECT DNI FROM PersonasOriginales)", conexion);

        comando.CommandTimeout = 600;
        return comando.ExecuteNonQuery();
    }

    // SOLO PARA VERIFICAR: cuenta en SQL cuantas personas tienen un nombre completo
    public int ContarPorNombre(string paterno, string materno, string nombres)
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT COUNT(*) FROM Personas " +
            "WHERE ApellidoPaterno = @paterno AND ApellidoMaterno = @materno AND Nombres = @nombres",
            conexion);

        comando.Parameters.Add("@paterno", SqlDbType.NVarChar, 60).Value = paterno;
        comando.Parameters.Add("@materno", SqlDbType.NVarChar, 60).Value = materno;
        comando.Parameters.Add("@nombres", SqlDbType.NVarChar, 100).Value = nombres;

        return Convert.ToInt32(comando.ExecuteScalar());
    }

    // SOLO PARA VERIFICAR: cuenta en SQL cuantas personas tienen
    // "PATERNO MATERNO NOMBRES" que empieza con el prefijo dado
    public int ContarPorPrefijo(string prefijo)
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT COUNT(*) FROM Personas " +
            "WHERE (ApellidoPaterno + ' ' + ApellidoMaterno + ' ' + Nombres) LIKE @patron",
            conexion);

        comando.CommandTimeout = 120;
        comando.Parameters.Add("@patron", SqlDbType.NVarChar, 230).Value = prefijo + "%";

        return Convert.ToInt32(comando.ExecuteScalar());
    }

    // SOLO PARA VERIFICAR: busca una persona directamente en SQL Server.
    // Sirve para comparar con el resultado de nuestra tabla Hash.
    public Persona? BuscarEnSql(string dni)
    {
        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT DNI, Nombres, ApellidoPaterno, ApellidoMaterno FROM Personas WHERE DNI = @dni",
            conexion);

        comando.Parameters.Add("@dni", SqlDbType.Char, 8).Value = dni;

        using SqlDataReader lector = comando.ExecuteReader();

        if (lector.Read())
        {
            return new Persona(
                lector.GetString(0),
                lector.GetString(1),
                lector.GetString(2),
                lector.GetString(3));
        }

        return null;
    }

    // SOLO PARA PRUEBAS: devuelve el DNI menor (menor = true) o el mayor (menor = false)
    public string? ObtenerDNIExtremo(bool menor)
    {
        string orden = menor ? "ASC" : "DESC";

        using SqlConnection conexion = new SqlConnection(CadenaConexion);
        conexion.Open();

        using SqlCommand comando = new SqlCommand(
            "SELECT TOP (1) DNI FROM Personas ORDER BY DNI " + orden, conexion);

        object? resultado = comando.ExecuteScalar();

        return resultado as string;
    }
}
