// Resultado de una busqueda por nombre.
// - Guarda hasta 'limite' personas (una pagina) y avisa si hay mas.
// - Aplica los filtros de apellidos y nombres (empieza con / contiene / exacta).
// - Cuenta cuantas personas coinciden en total.
public class ResultadoBusqueda
{
    public Persona[] Personas;       // personas de esta pagina (como maximo el limite)
    public int Cantidad;             // cuantas posiciones del arreglo se usaron
    public int TotalPersonas;        // cuantas personas coinciden en total
    public int NombresEncontrados;   // cuantos nodos del arbol (nombres completos) coinciden
    public int NodosVisitados;       // nodos del arbol recorridos: el costo de la busqueda
    public bool HayMas;              // true si quedaron coincidencias para la pagina siguiente

    // Filtros ya normalizados (texto vacio = no se filtra por ese campo)
    private string filtroApellidos;
    private string filtroNombres;
    private string modo;             // "prefijo", "contiene" o "exacta"

    // Paginacion: se devuelven las personas que vienen DESPUES de este DNI
    private string? despuesDNI;
    private bool cursorPasado;

    // Sin filtros: busqueda simple por prefijo de "Paterno Materno Nombres"
    public ResultadoBusqueda(int limite) : this(limite, "", "", "prefijo", null)
    {
    }

    public ResultadoBusqueda(int limite, string filtroApellidos, string filtroNombres,
                             string modo, string? despuesDNI)
    {
        Personas = new Persona[limite];
        Cantidad = 0;
        TotalPersonas = 0;
        NombresEncontrados = 0;
        NodosVisitados = 0;
        HayMas = false;

        this.filtroApellidos = filtroApellidos;
        this.filtroNombres = filtroNombres;
        this.modo = modo;
        this.despuesDNI = despuesDNI;
        cursorPasado = (despuesDNI == null);
    }

    // true si unos apellidos y nombres (normalizados) cumplen los filtros
    public bool CoincideNombre(string apellidos, string nombres)
    {
        return Coincide(apellidos, filtroApellidos) && Coincide(nombres, filtroNombres);
    }

    private bool Coincide(string valor, string filtro)
    {
        if (filtro.Length == 0)
            return true;

        if (modo == "exacta")
            return valor == filtro;

        if (modo == "contiene")
            return valor.Contains(filtro, StringComparison.Ordinal);

        return valor.StartsWith(filtro, StringComparison.Ordinal); // "prefijo"
    }

    // Recibe una persona que ya cumple los filtros
    public void Ofrecer(Persona persona)
    {
        // Paginacion: saltar personas hasta pasar la ultima de la pagina anterior
        if (!cursorPasado)
        {
            if (persona.DNI == despuesDNI)
                cursorPasado = true;
            return;
        }

        if (Cantidad < Personas.Length)
        {
            Personas[Cantidad] = persona;
            Cantidad++;
        }
        else
        {
            HayMas = true; // ya no cabe: hay al menos una para la pagina siguiente
        }
    }
}
