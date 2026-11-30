using System.Text;

public class TablaHash
{
    // Nodo de nuestra lista enlazada (encadenamiento)
    private class Nodo
    {
        public Persona Datos;      // Siempre tiene una persona
        public Nodo? Siguiente;    // Puede ser null: fin de la lista

        public Nodo(Persona datos)
        {
            Datos = datos;
            Siguiente = null;
        }
    }

    // Cada casilla apunta al primer nodo de su lista, o es null si está vacía
    private Nodo?[] tabla;
    private int capacidad;
    private int cantidad;

    public TablaHash(int capacidad)
    {
        this.capacidad = capacidad;
        tabla = new Nodo?[capacidad];
        cantidad = 0;
    }

    // Funcion hash propia (metodo de la division: DNI mod capacidad)
    private int FuncionHash(string dni)
    {
        int posicion = 0;

        for (int i = 0; i < dni.Length; i++)
        {
            int digito = dni[i] - '0';

            posicion = (posicion * 10 + digito) % capacidad;
        }

        return posicion;
    }

    // Insertar persona
    public bool Insertar(Persona persona)
    {
        if (!DNIValido(persona.DNI))
            return false;

        int posicion = FuncionHash(persona.DNI);

        Nodo? actual = tabla[posicion];

        // Comprobar si el DNI ya existe
        while (actual != null)
        {
            if (actual.Datos.DNI == persona.DNI)
                return false;

            actual = actual.Siguiente;
        }

        // Insertar al inicio de la lista enlazada
        Nodo nuevo = new Nodo(persona);

        nuevo.Siguiente = tabla[posicion];
        tabla[posicion] = nuevo;

        cantidad++;

        return true;
    }

    // Buscar persona por DNI (devuelve null si no existe)
    public Persona? Buscar(string dni)
    {
        if (!DNIValido(dni))
            return null;

        int posicion = FuncionHash(dni);

        Nodo? actual = tabla[posicion];

        while (actual != null)
        {
            if (actual.Datos.DNI == dni)
                return actual.Datos;

            actual = actual.Siguiente;
        }

        return null;
    }

    // Eliminar persona por DNI
    public bool Eliminar(string dni)
    {
        if (!DNIValido(dni))
            return false;

        int posicion = FuncionHash(dni);

        Nodo? actual = tabla[posicion];
        Nodo? anterior = null;

        while (actual != null)
        {
            if (actual.Datos.DNI == dni)
            {
                if (anterior == null)
                {
                    // Era el primero de la lista
                    tabla[posicion] = actual.Siguiente;
                }
                else
                {
                    // Estaba en medio o al final
                    anterior.Siguiente = actual.Siguiente;
                }

                cantidad--;

                return true;
            }

            anterior = actual;
            actual = actual.Siguiente;
        }

        return false;
    }

    // Validar DNI de ocho digitos
    public static bool DNIValido(string dni)
    {
        if (dni == null || dni.Length != 8)
            return false;

        for (int i = 0; i < dni.Length; i++)
        {
            if (dni[i] < '0' || dni[i] > '9')
                return false;
        }

        return true;
    }

    // SOLO PARA PRUEBAS: devuelve la posicion que la funcion hash asigna a un DNI
    public int ObtenerPosicion(string dni)
    {
        if (!DNIValido(dni))
            return -1;

        return FuncionHash(dni);
    }

    // SOLO PARA PRUEBAS: muestra la lista enlazada guardada en una posicion
    public void MostrarLista(int posicion)
    {
        if (posicion < 0 || posicion >= capacidad)
        {
            Console.WriteLine("Posicion fuera de rango");
            return;
        }

        Console.Write("Posicion " + posicion + ": ");

        Nodo? actual = tabla[posicion];

        while (actual != null)
        {
            Console.Write("[" + actual.Datos.DNI + "] -> ");
            actual = actual.Siguiente;
        }

        Console.WriteLine("null");
    }

    // Muestra en consola las metricas de colisiones y factor de carga
    public void MostrarEstadisticas()
    {
        Console.Write(ObtenerEstadisticas());
    }

    // Recorre toda la tabla y arma un texto con las metricas de colisiones y factor de carga
    public string ObtenerEstadisticas()
    {
        int ocupadas = 0;
        int vacias = 0;
        int longitudMaxima = 0;
        long sumaComparaciones = 0;

        // casillasPorLongitud[k] = cuantas casillas tienen una lista de k nodos
        // (la posicion 10 cuenta las listas de 10 o mas nodos)
        int[] casillasPorLongitud = new int[11];

        for (int i = 0; i < capacidad; i++)
        {
            // Medir la longitud de la lista enlazada de esta casilla
            int longitud = 0;
            Nodo? actual = tabla[i];

            while (actual != null)
            {
                longitud++;
                actual = actual.Siguiente;
            }

            if (longitud == 0)
                vacias++;
            else
                ocupadas++;

            if (longitud > longitudMaxima)
                longitudMaxima = longitud;

            if (longitud >= 10)
                casillasPorLongitud[10]++;
            else
                casillasPorLongitud[longitud]++;

            // Para encontrar el nodo 1 se hace 1 comparacion, el nodo 2 necesita 2, etc.
            // Total en una lista de L nodos: 1 + 2 + ... + L = L(L+1)/2
            sumaComparaciones += (long)longitud * (longitud + 1) / 2;
        }

        double factorCarga = (double)cantidad / capacidad;
        int colisiones = cantidad - ocupadas;
        double promedioListasOcupadas = ocupadas > 0 ? (double)cantidad / ocupadas : 0;
        double promedioComparaciones = cantidad > 0 ? (double)sumaComparaciones / cantidad : 0;

        StringBuilder texto = new StringBuilder();

        texto.AppendLine("ESTADISTICAS DE LA TABLA HASH");
        texto.AppendLine("  Capacidad (casillas):           " + capacidad);
        texto.AppendLine("  Elementos almacenados:          " + cantidad);
        texto.AppendLine("  Factor de carga (n / m):        " + factorCarga.ToString("F4"));
        texto.AppendLine("  Casillas ocupadas:              " + ocupadas);
        texto.AppendLine("  Casillas vacias:                " + vacias +
                         " (" + (100.0 * vacias / capacidad).ToString("F2") + " %)");
        texto.AppendLine("  Colisiones (elementos que no son primeros en su lista): " + colisiones);
        texto.AppendLine("  Longitud promedio de listas ocupadas: " + promedioListasOcupadas.ToString("F4"));
        texto.AppendLine("  Lista mas larga (peor caso):    " + longitudMaxima + " nodos");
        texto.AppendLine("  Comparaciones promedio en busqueda exitosa: " + promedioComparaciones.ToString("F4"));
        texto.AppendLine();
        texto.AppendLine("  Distribucion de longitudes de lista:");

        for (int k = 0; k <= 10; k++)
        {
            if (casillasPorLongitud[k] == 0)
                continue;

            string etiqueta = (k == 10) ? "10 o mas" : k.ToString();
            double porcentaje = 100.0 * casillasPorLongitud[k] / capacidad;

            texto.AppendLine("    Longitud " + etiqueta + ": " + casillasPorLongitud[k] +
                             " casillas (" + porcentaje.ToString("F2") + " %)");
        }

        return texto.ToString();
    }

    public int Cantidad
    {
        get { return cantidad; }
    }

    public int Capacidad
    {
        get { return capacidad; }
    }
}
