using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SolarRoofAI.Api.Domain;
using SolarRoofAI.PostgreSql.Schema;

namespace PostgreSqlSchemaTests;

[Trait("Category", "Model")]
public sealed class SchemaModelTests
{
    [Fact]
    public void Domain_scalars_retain_nullability_lengths_and_provider_types()
    {
        using var db = new PostgreSqlDbContext(PostgreSqlDbContextFactory.CreateOptions(PostgreSqlDbContextFactory.InspectionConnection));
        var nullability = new System.Reflection.NullabilityInfoContext();
        foreach (var entity in db.Model.GetEntityTypes().Where(e => e.ClrType.Assembly == typeof(Analysis).Assembly))
        foreach (var property in entity.GetProperties())
        {
            var clr = property.PropertyInfo!;
            var type = Nullable.GetUnderlyingType(clr.PropertyType) ?? clr.PropertyType;
            Assert.Equal(nullability.Create(clr).ReadState == System.Reflection.NullabilityState.Nullable, property.IsNullable);
            Assert.Equal(clr.GetCustomAttributes(typeof(MaxLengthAttribute), false).Cast<MaxLengthAttribute>().SingleOrDefault()?.Length, property.GetMaxLength());
            var expected = type == typeof(Guid) ? "uuid" : type == typeof(double) ? "double precision" :
                type == typeof(DateTime) ? "timestamp with time zone" : type == typeof(bool) ? "boolean" :
                type == typeof(byte[]) ? "bytea" : type == typeof(int) ? "integer" :
                property.GetMaxLength() is { } length ? $"character varying({length})" : "text";
            Assert.Equal(expected, property.GetColumnType());
            if (type == typeof(Guid) && property.IsPrimaryKey())
                Assert.Equal(ValueGenerated.Never, property.ValueGenerated);
        }
        Assert.Equal("LONGBLOB", typeof(Analysis).GetProperty(nameof(Analysis.ImageryBytes))!
            .GetCustomAttributes(typeof(ColumnAttribute), false).Cast<ColumnAttribute>().Single().TypeName);
    }

    [Theory]
    [InlineData("Host=example.invalid;Database=solarroof_pg_test_ci")]
    [InlineData("Host=127.0.0.1;Database=production")]
    [InlineData("Host=127.0.0.1;Database=solarroof_pg_test_")]
    [InlineData("Host=127.0.0.1;Database=solarroof_pg_test_bad-name")]
    [InlineData("Host=127.0.0.1,example.invalid;Database=solarroof_pg_test_ci")]
    [InlineData("Server=invalid;Unrecognized=should-not-be-echoed")]
    public void Unsafe_or_ambiguous_targets_are_rejected_without_echoing_configuration(string connection)
    {
        var error = Assert.Throws<ArgumentException>(() => PostgreSqlDbContextFactory.ValidateDisposableConnection(connection));
        Assert.DoesNotContain(connection, error.Message);
        Assert.DoesNotContain("should-not-be-echoed", error.ToString());
    }

    [Fact]
    public void Reference_dataset_lengths_are_enforced_in_column_types()
    {
        using var db = new PostgreSqlDbContext(PostgreSqlDbContextFactory.CreateOptions(PostgreSqlDbContextFactory.InspectionConnection));
        var reference = db.Model.FindEntityType(typeof(SolarRoofAI.PostgreSql.Schema.Models.ReferenceBuildingFootprint))!;
        Assert.Equal("character varying(16)", reference.FindProperty("QuadKey")!.GetColumnType());
        Assert.Equal("character varying(32)", reference.FindProperty("DatasetVersion")!.GetColumnType());
    }

    [Fact]
    public void Generated_schema_is_provider_specific_and_baseline_has_no_drift()
    {
        using var db = new PostgreSqlDbContext(PostgreSqlDbContextFactory.CreateOptions(PostgreSqlDbContextFactory.InspectionConnection));
        Assert.False(db.Database.HasPendingModelChanges());
        var sql = db.Database.GenerateCreateScript();
        Assert.Contains("bytea", sql);
        Assert.Contains("timestamp with time zone", sql);
        Assert.Contains("CREATE EXTENSION IF NOT EXISTS postgis", sql);
        foreach (var forbidden in new[] { "LONGBLOB", "longtext", "MySql", "AUTO_INCREMENT", "char(36)" })
            Assert.DoesNotContain(forbidden, sql, StringComparison.OrdinalIgnoreCase);
        Assert.All(db.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()), fk =>
        {
            Assert.True(fk.IsRequired);
            Assert.Equal(DeleteBehavior.Cascade, fk.DeleteBehavior);
        });
    }
}
