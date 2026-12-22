using OpenSSC.Bluetooth;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Sessions;

namespace OpenSSC.AppTests;

/// <summary>The parts of the Bluetooth project that need no radio: service IDs, addresses and the Fast Pair advert.</summary>
public class BluetoothTests
{
    [Fact] // Sound Connect comes first: some of its devices also offer the older Tandem service
    public void RfcommServices_AreTriedInThisOrder() => Assert.Equal(
    [
        "956c7b26-d49a-4ba8-b03f-b17d393cb6e2 SoundConnect Gen2",
        "96cc203e-5068-46ad-b32d-e316f5e069ba SoundConnect Gen1",
        "e2b63c39-7db1-3fb0-a84b-9ad4267b6c95 SoundConnect Gen2",
        "ba69e0f5-16e3-2db3-ad46-68503e20cc96 SoundConnect Gen1",
        "764cbf0d-bbcb-438f-a8bb-6b92759d6053 MusicCentreMc1 ",
        "53609d75-926b-bba8-8f43-cbbb0dbf4c76 MusicCentreMc1 ",
        "b9b213ce-eeab-49e4-8fd9-aa478ed1b26b MusicCentreTandem ",
        "6bb2d18e-47aa-d98f-e449-abeece13b2b9 MusicCentreTandem ",
    ], ControlServiceIds.RfcommServices.Select(s => $"{s.Uuid} {s.Protocol} {s.Generation}"));

    [Fact]
    public void ReversedServices_AreTheSameBytesBackwards() => Assert.All(
    [
        (ControlServiceIds.RfcommGen1, ControlServiceIds.RfcommGen1Reversed),
        (ControlServiceIds.RfcommGen2, ControlServiceIds.RfcommGen2Reversed),
        (ControlServiceIds.MusicCentreTandem, ControlServiceIds.MusicCentreTandemReversed),
        (ControlServiceIds.MusicCentreMc1, ControlServiceIds.MusicCentreMc1Reversed),
    ], pair => Assert.Equal(pair.Item1.ToByteArray(bigEndian: true).Reverse(), pair.Item2.ToByteArray(bigEndian: true)));

    [Fact]
    public void ServiceForDevicesThatConnectThemselves() =>
        Assert.Equal("91819d50-5d72-4478-a001-29eb2c763568", ControlServiceIds.MusicCentreHost.ToString());

    [Fact] // characterisation: never used with a device
    public void GattServices() => Assert.Equal(
    [
        "5b833e20 5b833c60 5b833c61 Gen2",
        "5b833e21 5b833c62 5b833c63 Gen2",
        "5b833e23 5b833c62 5b833c63 Gen1",
        "5b833e24 5b833c64 5b833c65 Gen1",
        "5b833e25 5b833c66 5b833c67 ",
    ], ControlServiceIds.GattFamilies.Select(f =>
    {
        Assert.All([f.Service, f.HostToDevice, f.DeviceToHost], id => Assert.EndsWith("-6bc7-4802-8e9a-723ceca4bd8f", id.ToString()));
        return $"{f.Service.ToString()[..8]} {f.HostToDevice.ToString()[..8]} {f.DeviceToHost.ToString()[..8]} {f.Generation}";
    }));

    [Theory]
    [InlineData("2CFE0A1B2C", true, "0A1B2C")]     // in pairing mode: only the model ID
    [InlineData("2CFE", true, null)]
    [InlineData("2CFE0A1B", true, null)]
    [InlineData("2CFE00401122334455", true, null)] // paired already: account data
    [InlineData("FE2C0A1B2C", false, null)]
    [InlineData("2C", false, null)]
    [InlineData("", false, null)]
    public void FastPairAdvert(string data, bool isFastPair, string? model)
    {
        Assert.Equal(isFastPair, FastPairAdvertisement.TryReadServiceData(Convert.FromHexString(data), out var modelId));
        Assert.Equal(model, modelId);
    }

    [Theory]
    [InlineData("AC:80:0A:12:34:56", true)]
    [InlineData("(ac:80:0a:12:34:56)", true)]
    [InlineData("AC800A123456", true)]
    [InlineData("AC:80:0A:12:34", false)]
    [InlineData("", false)]
    public void Addresses(string text, bool isAddress)
    {
        Assert.Equal(isAddress, BluetoothAddressFormat.TryParse(text, out ulong address));
        if (isAddress) Assert.Equal("AC:80:0A:12:34:56", BluetoothAddressFormat.ToText(address));
    }
}
