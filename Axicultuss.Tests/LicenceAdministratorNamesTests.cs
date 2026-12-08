using System.Collections.Generic;
using System.Data.SQLite;
using Xunit;

namespace Axicultus.Tests;

public class LicenceAdministratorNamesTests
{
    [Fact]
    public void SavedNamesAreFoundByTheLoadQueryAndReplaceTheOldOnes()
    {
        using var connection = new SQLiteConnection("Data Source=:memory:");
        connection.Open();
        // The table as the songs database has it: columns without a type; an old row with Ref stored as text.
        using (var create = new SQLiteCommand("""
            CREATE TABLE "LICENCE" ("ADMINISTRATOR", "REF");
            INSERT INTO LICENCE VALUES ('Old', '5');
            """, connection))
        {
            create.ExecuteNonQuery();
        }

        Gf.SaveLicenceAdministratorNames(connection, ["", "", "", "", " OneLicense ", "", "", "Mine", ""]);

        var found = new Dictionary<long, string>();
        // LoadLicAdminDetails's query
        using (var select = new SQLiteCommand("select * from LICENCE where Ref >=4 and Ref < 9", connection))
        using (var reader = select.ExecuteReader())
        {
            while (reader.Read()) found[(long)reader["REF"]] = (string)reader["ADMINISTRATOR"];
        }
        Assert.Equal(new Dictionary<long, string> { [4] = "OneLicense", [7] = "Mine" }, found);
        using var count = new SQLiteCommand("select count(*) from LICENCE", connection);
        Assert.Equal(2L, count.ExecuteScalar());
    }
}
