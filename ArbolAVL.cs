using System.Globalization;
using System.Text;

public class ArbolAVL
{
    // Nodo de la lista de personas que comparten el mismo nombre completo
    private class NodoPersona
    {
        public Persona Datos;
        public NodoPersona? Siguiente;

        public NodoPersona(Persona datos)
        {
            Datos = datos;
            Siguiente = null;
        }
    }

    // Nodo del arbol AVL: una clave (nombre completo) y su lista de personas
    private class NodoAVL
    {
        public string Clave;              // "PATERNO MATERNO NOMBRES" normalizado: orden del arbol
        public string Apellidos;          // "PATERNO MATERNO" normalizado (para los filtros)
        public string Nombres;            // "NOMBRES" normalizado (para los filtros)
        public NodoPersona? Personas;     // lista enlazada de personas con esa clave
        public int CantidadPersonas;
        public int Altura;                // altura del subarbol que empieza en este nodo
        public NodoAVL? Izquierdo;
        public NodoAVL? Derecho;

        public NodoAVL(string clave, string apellidos, string nombres, Persona persona)
        {
            Clave = clave;
            Apellidos = apellidos;
            Nombres = nombres;
            Personas = new NodoPersona(persona);
            CantidadPersonas = 1;
            Altura = 1;                   // un nodo nuevo es una hoja
            Izquierdo = null;
            Derecho = null;
        }
    }

    private NodoAVL? raiz;
    private int cantidadNodos;        // nombres completos distintos
    private int cantidadPersonas;     // personas en total
    private long rotaciones;          // rotaciones hechas (para metricas)
    private int ultimasComparaciones; // comparaciones de la ultima busqueda exacta
    private bool seElimino;           // indica si la ultima eliminacion encontro a la persona

    public ArbolAVL()
    {
        raiz = null;
        cantidadNodos = 0;
        cantidadPersonas = 0;
        rotaciones = 0;
        ultimasComparaciones = 0;
        seElimino = false;
    }

    // ================= NORMALIZACION =================

    // Deja el texto sin tildes, en mayusculas y con un solo espacio entre palabras.
    // "  García   Ríos " -> "GARCIA RIOS"
    public static string Normalizar(string texto)
    {
        // 1. Las tildes solo se revisan si el texto tiene caracteres no ASCII (rapido en el caso comun)
        bool tieneEspeciales = false;
        foreach (char c in texto)
        {
            if (c > 127)
            {
                tieneEspeciales = true;
                break;
            }
        }

        if (tieneEspeciales)
        {
            // FormD separa cada letra de su tilde: "í" -> "i" + tilde. Luego se descartan las tildes.
            string descompuesto = texto.Normalize(NormalizationForm.FormD);
            StringBuilder sinTildes = new StringBuilder(descompuesto.Length);

            foreach (char c in descompuesto)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sinTildes.Append(c);
            }

            texto = sinTildes.ToString();
        }

        // 2. Un solo espacio entre palabras y todo en mayusculas
        string[] palabras = texto.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", palabras).ToUpperInvariant();
    }

    // Clave de ordenamiento: apellidos primero, luego nombres
    private static string GenerarClave(string paterno, string materno, string nombres)
    {
        return Normalizar(paterno + " " + materno) + " " + Normalizar(nombres);
    }

    // ================= INSERCION =================

    public void Insertar(Persona persona)
    {
        string apellidos = Normalizar(persona.ApellidoPaterno + " " + persona.ApellidoMaterno);
        string nombres = Normalizar(persona.Nombres);
        string clave = apellidos + " " + nombres;

        raiz = InsertarRecursivo(raiz, clave, apellidos, nombres, persona);
        cantidadPersonas++;
    }

    private NodoAVL InsertarRecursivo(NodoAVL? nodo, string clave, string apellidos, string nombres, Persona persona)
    {
        // 1. Insercion normal de arbol binario de busqueda
        if (nodo == null)
        {
            cantidadNodos++;
            return new NodoAVL(clave, apellidos, nombres, persona);
        }

        int comparacion = string.CompareOrdinal(clave, nodo.Clave);

        if (comparacion < 0)
        {
            nodo.Izquierdo = InsertarRecursivo(nodo.Izquierdo, clave, apellidos, nombres, persona);
        }
        else if (comparacion > 0)
        {
            nodo.Derecho = InsertarRecursivo(nodo.Derecho, clave, apellidos, nombres, persona);
        }
        else
        {
            // La clave ya existe: la persona se agrega al inicio de la lista.
            // El arbol no cambia de forma, asi que no hay que rebalancear.
            NodoPersona nuevo = new NodoPersona(persona);
            nuevo.Siguiente = nodo.Personas;
            nodo.Personas = nuevo;
            nodo.CantidadPersonas++;
            return nodo;
        }

        // 2. Al volver de la recursion, actualizar la altura de este nodo
        ActualizarAltura(nodo);

        // 3. Si quedo desbalanceado, rotar
        return Balancear(nodo);
    }

    // ================= BALANCEO =================

    private int AlturaDe(NodoAVL? nodo)
    {
        if (nodo == null)
            return 0;

        return nodo.Altura;
    }

    private void ActualizarAltura(NodoAVL nodo)
    {
        nodo.Altura = 1 + Math.Max(AlturaDe(nodo.Izquierdo), AlturaDe(nodo.Derecho));
    }

    // Factor de balance = altura izquierda - altura derecha. En un AVL debe ser -1, 0 o +1.
    private int FactorBalance(NodoAVL nodo)
    {
        return AlturaDe(nodo.Izquierdo) - AlturaDe(nodo.Derecho);
    }

    private NodoAVL Balancear(NodoAVL nodo)
    {
        int balance = FactorBalance(nodo);

        // Cargado a la izquierda (balance = +2)
        if (balance > 1)
        {
            NodoAVL? hijo = nodo.Izquierdo;

            // Caso Izquierda-Derecha: rotacion doble (primero el hijo a la izquierda)
            if (hijo != null && FactorBalance(hijo) < 0)
                nodo.Izquierdo = RotarIzquierda(hijo);

            // Caso Izquierda-Izquierda (o segunda parte de la doble)
            return RotarDerecha(nodo);
        }

        // Cargado a la derecha (balance = -2)
        if (balance < -1)
        {
            NodoAVL? hijo = nodo.Derecho;

            // Caso Derecha-Izquierda: rotacion doble (primero el hijo a la derecha)
            if (hijo != null && FactorBalance(hijo) > 0)
                nodo.Derecho = RotarDerecha(hijo);

            // Caso Derecha-Derecha (o segunda parte de la doble)
            return RotarIzquierda(nodo);
        }

        return nodo; // ya esta balanceado
    }

    // Rotacion simple a la derecha
    //        y              x
    //       / \            / \
    //      x   C   =>     A   y
    //     / \                / \
    //    A   B              B   C
    private NodoAVL RotarDerecha(NodoAVL y)
    {
        NodoAVL? x = y.Izquierdo;
        if (x == null)
            return y; // no deberia ocurrir; protege contra un error

        NodoAVL? b = x.Derecho;

        x.Derecho = y;
        y.Izquierdo = b;

        ActualizarAltura(y); // primero y, porque ahora es hijo de x
        ActualizarAltura(x);

        rotaciones++;
        return x;            // x es la nueva raiz de este subarbol
    }

    // Rotacion simple a la izquierda (espejo de la anterior)
    //      x                  y
    //     / \                / \
    //    A   y      =>      x   C
    //       / \            / \
    //      B   C          A   B
    private NodoAVL RotarIzquierda(NodoAVL x)
    {
        NodoAVL? y = x.Derecho;
        if (y == null)
            return x;

        NodoAVL? b = y.Izquierdo;

        y.Izquierdo = x;
        x.Derecho = b;

        ActualizarAltura(x);
        ActualizarAltura(y);

        rotaciones++;
        return y;
    }

    // ================= BUSQUEDA EXACTA =================

    // Devuelve todas las personas con ese nombre completo (arreglo vacio si no hay)
    public Persona[] BuscarExacto(string paterno, string materno, string nombres)
    {
        string clave = GenerarClave(paterno, materno, nombres);

        NodoAVL? actual = raiz;
        ultimasComparaciones = 0;

        while (actual != null)
        {
            ultimasComparaciones++;
            int comparacion = string.CompareOrdinal(clave, actual.Clave);

            if (comparacion == 0)
                return CopiarLista(actual);

            if (comparacion < 0)
                actual = actual.Izquierdo;
            else
                actual = actual.Derecho;
        }

        return new Persona[0];
    }

    // Copia la lista enlazada del nodo a un arreglo, solo para entregar el resultado
    private Persona[] CopiarLista(NodoAVL nodo)
    {
        Persona[] resultado = new Persona[nodo.CantidadPersonas];

        NodoPersona? actual = nodo.Personas;
        int i = 0;

        while (actual != null)
        {
            resultado[i] = actual.Datos;
            i++;
            actual = actual.Siguiente;
        }

        return resultado;
    }

    // ================= BUSQUEDA POR RANGO (PREFIJO) =================

    // Recorre solo la zona del arbol cuyas claves empiezan con 'rango' (orden alfabetico).
    // Con rango vacio recorre todo el arbol (busquedas "contiene" o solo por nombres).
    // Cada nodo de la zona se revisa con los filtros del resultado.
    public void Buscar(string rango, ResultadoBusqueda resultado)
    {
        BuscarRangoRecursivo(raiz, rango, resultado);
    }

    // Busqueda parcial simple por "Paterno Materno Nombres" (la usan las pruebas)
    public ResultadoBusqueda BuscarPorPrefijo(string texto, int limite)
    {
        ResultadoBusqueda resultado = new ResultadoBusqueda(limite);

        string prefijo = Normalizar(texto);

        // Un texto vacio coincidiria con todo el arbol: no se permite aqui
        if (prefijo.Length == 0)
            return resultado;

        Buscar(prefijo, resultado);

        return resultado;
    }

    private void BuscarRangoRecursivo(NodoAVL? nodo, string rango, ResultadoBusqueda resultado)
    {
        if (nodo == null)
            return;

        resultado.NodosVisitados++;

        if (nodo.Clave.StartsWith(rango, StringComparison.Ordinal))
        {
            // Este nodo esta en el rango: puede haber mas a ambos lados.
            // Orden izquierda - nodo - derecha: los resultados salen en orden alfabetico.
            BuscarRangoRecursivo(nodo.Izquierdo, rango, resultado);
            RevisarNodo(nodo, resultado);
            BuscarRangoRecursivo(nodo.Derecho, rango, resultado);
        }
        else if (string.CompareOrdinal(nodo.Clave, rango) < 0)
        {
            // La clave es menor que el rango: solo puede haber coincidencias a la derecha
            BuscarRangoRecursivo(nodo.Derecho, rango, resultado);
        }
        else
        {
            // La clave es mayor y no coincide: solo puede haber coincidencias a la izquierda
            BuscarRangoRecursivo(nodo.Izquierdo, rango, resultado);
        }
    }

    // Si el nombre del nodo pasa los filtros, cuenta sus personas y entrega las que quepan
    private void RevisarNodo(NodoAVL nodo, ResultadoBusqueda resultado)
    {
        if (!resultado.CoincideNombre(nodo.Apellidos, nodo.Nombres))
            return;

        resultado.NombresEncontrados++;
        resultado.TotalPersonas += nodo.CantidadPersonas;

        NodoPersona? actual = nodo.Personas;

        // Se deja de recorrer la lista cuando la pagina ya esta llena
        while (actual != null && !resultado.HayMas)
        {
            resultado.Ofrecer(actual.Datos);
            actual = actual.Siguiente;
        }
    }

    // ================= ELIMINACION =================

    // Elimina una persona del arbol. Si su nodo queda sin personas, el nodo se borra y se rebalancea.
    public bool Eliminar(Persona persona)
    {
        string clave = GenerarClave(persona.ApellidoPaterno, persona.ApellidoMaterno, persona.Nombres);

        seElimino = false;
        raiz = EliminarRecursivo(raiz, clave, persona.DNI);

        if (seElimino)
            cantidadPersonas--;

        return seElimino;
    }

    private NodoAVL? EliminarRecursivo(NodoAVL? nodo, string clave, string dni)
    {
        if (nodo == null)
            return null; // la clave no existe en el arbol

        int comparacion = string.CompareOrdinal(clave, nodo.Clave);

        if (comparacion < 0)
        {
            nodo.Izquierdo = EliminarRecursivo(nodo.Izquierdo, clave, dni);
        }
        else if (comparacion > 0)
        {
            nodo.Derecho = EliminarRecursivo(nodo.Derecho, clave, dni);
        }
        else
        {
            // 1. Quitar a la persona de la lista del nodo
            seElimino = QuitarDeLista(nodo, dni);

            // 2. Si no estaba, o si la lista todavia tiene personas, el arbol no cambia
            if (!seElimino || nodo.Personas != null)
                return nodo;

            // 3. La lista quedo vacia: se borra el nodo del arbol
            cantidadNodos--;

            // Con 0 o 1 hijo: el hijo ocupa su lugar
            if (nodo.Izquierdo == null)
                return nodo.Derecho;
            if (nodo.Derecho == null)
                return nodo.Izquierdo;

            // Con 2 hijos: se reemplaza por el sucesor (el menor del subarbol derecho)
            NodoAVL sucesor = nodo.Derecho;
            while (sucesor.Izquierdo != null)
                sucesor = sucesor.Izquierdo;

            nodo.Clave = sucesor.Clave;
            nodo.Apellidos = sucesor.Apellidos;
            nodo.Nombres = sucesor.Nombres;
            nodo.Personas = sucesor.Personas;
            nodo.CantidadPersonas = sucesor.CantidadPersonas;

            // Quitar el nodo del sucesor de su posicion original
            nodo.Derecho = QuitarMinimo(nodo.Derecho);
        }

        // Al volver de la recursion: actualizar altura y rebalancear (igual que al insertar)
        ActualizarAltura(nodo);
        return Balancear(nodo);
    }

    // Quita el nodo mas a la izquierda de un subarbol, rebalanceando en el camino
    private NodoAVL? QuitarMinimo(NodoAVL nodo)
    {
        if (nodo.Izquierdo == null)
            return nodo.Derecho;

        nodo.Izquierdo = QuitarMinimo(nodo.Izquierdo);
        ActualizarAltura(nodo);
        return Balancear(nodo);
    }

    // Quita de la lista del nodo a la persona con ese DNI (igual que en la tabla Hash)
    private bool QuitarDeLista(NodoAVL nodo, string dni)
    {
        NodoPersona? actual = nodo.Personas;
        NodoPersona? anterior = null;

        while (actual != null)
        {
            if (actual.Datos.DNI == dni)
            {
                if (anterior == null)
                    nodo.Personas = actual.Siguiente;
                else
                    anterior.Siguiente = actual.Siguiente;

                nodo.CantidadPersonas--;
                return true;
            }

            anterior = actual;
            actual = actual.Siguiente;
        }

        return false;
    }

    // ================= VERIFICACION Y PRUEBAS =================

    // Comprueba que el arbol cumple todas las reglas del AVL:
    // orden correcto, alturas guardadas correctas y balance entre -1 y +1
    public bool VerificarAVL()
    {
        return VerificarRecursivo(raiz, null, null) >= 0;
    }

    // Devuelve la altura real del subarbol, o -1 si encuentra un error
    private int VerificarRecursivo(NodoAVL? nodo, string? minimo, string? maximo)
    {
        if (nodo == null)
            return 0;

        // Orden: todo lo de la izquierda es menor y todo lo de la derecha es mayor
        if (minimo != null && string.CompareOrdinal(nodo.Clave, minimo) <= 0)
            return -1;
        if (maximo != null && string.CompareOrdinal(nodo.Clave, maximo) >= 0)
            return -1;

        int alturaIzq = VerificarRecursivo(nodo.Izquierdo, minimo, nodo.Clave);
        int alturaDer = VerificarRecursivo(nodo.Derecho, nodo.Clave, maximo);

        if (alturaIzq < 0 || alturaDer < 0)
            return -1;

        if (Math.Abs(alturaIzq - alturaDer) > 1)
            return -1;

        int altura = 1 + Math.Max(alturaIzq, alturaDer);

        if (altura != nodo.Altura)
            return -1;

        return altura;
    }

    // SOLO PARA PRUEBAS PEQUENAS: dibuja el arbol de lado (la raiz queda a la izquierda)
    public void MostrarArbol()
    {
        MostrarArbolRecursivo(raiz, 0);
    }

    private void MostrarArbolRecursivo(NodoAVL? nodo, int nivel)
    {
        if (nodo == null)
            return;

        MostrarArbolRecursivo(nodo.Derecho, nivel + 1);
        Console.WriteLine("   " + new string(' ', nivel * 8) + nodo.Clave + " (" + nodo.CantidadPersonas + ")");
        MostrarArbolRecursivo(nodo.Izquierdo, nivel + 1);
    }

    // ================= PROPIEDADES =================

    public int CantidadNodos { get { return cantidadNodos; } }
    public int CantidadPersonas { get { return cantidadPersonas; } }
    public int Altura { get { return AlturaDe(raiz); } }
    public long Rotaciones { get { return rotaciones; } }
    public int UltimasComparaciones { get { return ultimasComparaciones; } }
}
