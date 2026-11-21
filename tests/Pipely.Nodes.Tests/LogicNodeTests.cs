using Pipely.Nodes.Logic;
using Pipely.Nodes.Triggers;
using static Pipely.Nodes.Tests.NodeHarness;

namespace Pipely.Nodes.Tests;

public sealed class LogicNodeTests
{
    [Fact]
    public async Task Manual_PassesItemsThrough_OrEmitsOneEmptyItem()
    {
        var withItems = await RunAsync(new ManualTrigger(), Context(new { }, [Item(new { a = 1 })]));
        var withoutItems = await RunAsync(new ManualTrigger(), Context(new { }, []));

        Assert.Equal(1, withItems.Outputs["main"][0]["a"]!.GetValue<int>());
        Assert.Empty(Assert.Single(withoutItems.Outputs["main"]));
    }

    [Fact]
    public async Task Set_AddsFieldsPerItem_KeepingOthers()
    {
        var parameters = new { fields = new object[] { new { name = "total", value = "{{ $json.qty * 2 }}" }, new { name = "tag", value = "x" } } };

        var result = await RunAsync(new SetNode(), Context(parameters, [Item(new { qty = 2, keep = true }), Item(new { qty = 5 })]));
        var items = result.Outputs["main"];

        Assert.Equal(4, items[0]["total"]!.GetValue<int>());
        Assert.True(items[0]["keep"]!.GetValue<bool>());
        Assert.Equal(10, items[1]["total"]!.GetValue<int>());
        Assert.Equal("x", items[1]["tag"]!.GetValue<string>());
    }

    [Fact]
    public async Task Set_KeepOnlySet_DropsOtherFields()
    {
        var parameters = new { keepOnlySet = true, fields = new[] { new { name = "id", value = "{{ $json.id }}" } } };

        var result = await RunAsync(new SetNode(), Context(parameters, [Item(new { id = 7, secret = "x" })]));

        var item = Assert.Single(result.Outputs["main"]);
        Assert.Equal(["id"], item.Select(kv => kv.Key));
    }

    [Fact]
    public async Task If_RoutesByCondition()
    {
        var parameters = new { condition = "{{ $json.status !== 200 }}" };
        var items = new[] { Item(new { status = 200 }), Item(new { status = 500 }), Item(new { status = 404 }) };

        var result = await RunAsync(new IfNode(), Context(parameters, items));

        Assert.Equal([500, 404], result.Outputs["true"].Select(i => i["status"]!.GetValue<int>()));
        Assert.Equal([200], result.Outputs["false"].Select(i => i["status"]!.GetValue<int>()));
    }

    [Fact]
    public async Task If_NonBooleanCondition_Fails()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(new IfNode(), Context(new { condition = "{{ $json.name }}" }, [Item(new { name = "x" })])));
    }
}
