-- Crea la base de datos y la tabla que usa el motor.
-- Ejecutar en SQL Server Management Studio (SSMS) conectado a la instancia local.
-- Los datos (1 000 000 de personas ficticias) se cargan aparte con el generador de datos del equipo.

IF DB_ID('MotorDNI') IS NULL
    CREATE DATABASE MotorDNI;
GO

USE MotorDNI;
GO

IF OBJECT_ID('Personas') IS NULL
CREATE TABLE Personas
(
    DNI CHAR(8) NOT NULL,
    Nombres NVARCHAR(100) NOT NULL,
    ApellidoPaterno NVARCHAR(60) NOT NULL,
    ApellidoMaterno NVARCHAR(60) NOT NULL,

    CONSTRAINT PK_Personas PRIMARY KEY (DNI)
);
GO

-- Comprobaciones
SELECT COUNT(*) AS TotalRegistros FROM Personas;
SELECT COUNT(DISTINCT DNI) AS DNIUnicos FROM Personas;
