public class Persona
{
    public string DNI { get; set; }
    public string Nombres { get; set; }
    public string ApellidoPaterno { get; set; }
    public string ApellidoMaterno { get; set; }

    public Persona(string dni, string nombres,
        string apellidoPaterno, string apellidoMaterno)
    {
        DNI = dni;
        Nombres = nombres;
        ApellidoPaterno = apellidoPaterno;
        ApellidoMaterno = apellidoMaterno;
    }
}
