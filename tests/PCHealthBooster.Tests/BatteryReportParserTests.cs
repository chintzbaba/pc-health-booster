using PCHealthBooster.Services;

namespace PCHealthBooster.Tests;

public class BatteryReportParserTests
{
    private const string SampleReport = """
        <?xml version="1.0" encoding="utf-8"?>
        <BatteryReport xmlns="http://schemas.microsoft.com/battery/2012">
          <ReportInformation><ScanTime>2026-12-24T10:00:00</ScanTime></ReportInformation>
          <Batteries>
            <Battery>
              <Id>DELL ABC1234</Id>
              <Manufacturer>SMP</Manufacturer>
              <DesignCapacity>50000</DesignCapacity>
              <FullChargeCapacity>41000</FullChargeCapacity>
              <CycleCount>312</CycleCount>
            </Battery>
          </Batteries>
        </BatteryReport>
        """;

    [Fact]
    public void ParseCapacities_ReadsDesignAndFullCharge()
    {
        var (design, full) = BatteryReportParser.ParseCapacities(SampleReport);

        Assert.Equal(50000, design);
        Assert.Equal(41000, full);
    }

    [Fact]
    public void ParseCapacities_TwoBatteries_AreCombined()
    {
        const string battery = "<Battery><DesignCapacity>20000</DesignCapacity><FullChargeCapacity>15000</FullChargeCapacity></Battery>";
        Assert.Equal((40000, 30000), BatteryReportParser.ParseCapacities($"<r><Batteries>{battery}{battery}</Batteries></r>"));
    }

    [Fact]
    public void ParseCapacities_UnderscoredElementNames_AreAccepted()
    {
        const string xml = "<r><Design_Capacity>40000</Design_Capacity><Full_Charge_Capacity>30000</Full_Charge_Capacity></r>";

        var (design, full) = BatteryReportParser.ParseCapacities(xml);

        Assert.Equal(40000, design);
        Assert.Equal(30000, full);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("this is not xml")]
    [InlineData("<r><Unrelated>1</Unrelated></r>")]
    public void ParseCapacities_BadOrIrrelevantInput_ReturnsNulls(string? xml)
    {
        var (design, full) = BatteryReportParser.ParseCapacities(xml);

        Assert.Null(design);
        Assert.Null(full);
    }

    [Fact]
    public void ParseCapacities_NonNumericValue_ReturnsNullForThatField()
    {
        const string xml = "<r><DesignCapacity>n/a</DesignCapacity><FullChargeCapacity>1000</FullChargeCapacity></r>";

        var (design, full) = BatteryReportParser.ParseCapacities(xml);

        Assert.Null(design);
        Assert.Equal(1000, full);
    }

    [Theory]
    [InlineData(50000, 41000, 82)]
    [InlineData(50000, 50000, 100)]
    [InlineData(50000, 60000, 100)]   // clamped: some firmware reports full > design
    [InlineData(50000, 0, 0)]
    [InlineData(0, 41000, null)]      // division by zero guarded
    [InlineData(null, 41000, null)]
    [InlineData(50000, null, null)]
    public void ComputeHealthPercent_HandlesEdgeCases(int? design, int? full, int? expected)
    {
        Assert.Equal(expected, BatteryReportParser.ComputeHealthPercent(design, full));
    }
}
