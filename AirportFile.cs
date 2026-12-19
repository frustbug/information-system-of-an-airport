using System;
using System.Data;
using System.IO;
using System.Xml;

namespace AirportSystem;

// Saving the DataSet to an XML file and loading it (Section 2.4).
public static class AirportFile
{
    // Reads the file. On an error the DataSet is left empty and the error is passed to the caller.
    public static void Load(AirportDataSet data, string fileName)
    {
        data.Clear();
        try
        {
            data.ReadXml(fileName);
            data.AcceptChanges();
            data.ResetAutoIncrement();
        }
        catch
        {
            data.Clear();
            throw;
        }
    }

    // Writes to a temporary file first, so a failed save never damages the old file.
    public static void Save(AirportDataSet data, string fileName)
    {
        string full = Path.GetFullPath(fileName);
        string temp = full + ".tmp";
        data.WriteXml(temp);
        File.Move(temp, full, overwrite: true);
        data.AcceptChanges();
    }

    public static bool IsFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or XmlException or ConstraintException
            or FormatException or ArgumentException or InvalidOperationException;
}
