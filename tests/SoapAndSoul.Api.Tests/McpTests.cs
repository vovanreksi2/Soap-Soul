using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SoapAndSoul.Domain.Catalog;
using SoapAndSoul.Domain.Contracts;

namespace SoapAndSoul.Api.Tests;

/// <summary>Drives the MCP endpoint with a real MCP client, as an assistant would.</summary>
public class McpTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<McpClient> ConnectAsync(HttpClient? http = null)
    {
        http ??= factory.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(http.BaseAddress!, "/mcp"), TransportMode = HttpTransportMode.StreamableHttp },
            http, ownsHttpClient: false);
        return await McpClient.CreateAsync(transport);
    }

    private static async Task<JsonElement> Call(McpClient mcp, string tool, Dictionary<string, object?> args)
    {
        var result = await mcp.CallToolAsync(tool, args);
        var text = string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text));
        Assert.True(result.IsError != true, text);
        return JsonDocument.Parse(text).RootElement;
    }

    [Fact]
    public async Task When_tools_are_listed_Then_the_main_tools_are_there()
    {
        await using var mcp = await ConnectAsync();

        var names = (await mcp.ListToolsAsync()).Select(t => t.Name).ToList();

        Assert.Superset(new HashSet<string>
        {
            "list_categories", "list_ingredients", "create_ingredient", "update_ingredient", "delete_ingredient",
            "list_recipes", "get_recipe", "create_recipe", "update_recipe",
            "add_recipe_ingredient", "set_recipe_ingredient_amount", "remove_recipe_ingredient", "delete_recipe",
        }, names.ToHashSet());
    }

    [Fact]
    public async Task When_tools_are_listed_Then_no_category_enum_offers_an_obsolete_key()
    {
        await using var mcp = await ConnectAsync();

        var tools = await mcp.ListToolsAsync();
        var create = tools.Single(t => t.Name == "create_ingredient").JsonSchema.GetProperty("properties").GetProperty("category").GetRawText();
        var filter = tools.Single(t => t.Name == "list_ingredients").JsonSchema.GetProperty("properties").GetProperty("category").GetRawText();

        foreach (var schema in new[] { create, filter })
        {
            Assert.Contains("\"CandleMold\"", schema);
            Assert.Contains("\"Tools\"", schema);
            Assert.DoesNotContain("\"Decor\"", schema);
        }
        Assert.Contains("\"Candle\"", tools.Single(t => t.Name == "list_categories").JsonSchema.GetProperty("properties").GetProperty("line").GetRawText());
    }

    [Fact]
    public async Task When_tools_are_described_Then_the_lines_and_vessels_come_from_the_line_definitions()
    {
        await using var mcp = await ConnectAsync();

        var tools = await mcp.ListToolsAsync();
        var line = tools.Single(t => t.Name == "list_categories").JsonSchema.GetProperty("properties").GetProperty("line").GetProperty("description").GetString();
        var capacity = tools.Single(t => t.Name == "create_ingredient").JsonSchema.GetProperty("properties").GetProperty("capacity").GetProperty("description").GetString();
        var weight = tools.Single(t => t.Name == "create_recipe").JsonSchema.GetProperty("properties").GetProperty("weight").GetProperty("description").GetString();

        Assert.Equal("Product line: Candle, Soap or Perfume.", line);
        Assert.Contains("Container (g), CandleMold (g), Mold (g) or Bottle (ml)", capacity);
        Assert.Contains("Container (g), CandleMold (g), Mold (g) or Bottle (ml)", weight);
        Assert.Contains("Candle recipes have none: it is ignored there. In the other lines the vessel sets it automatically.", weight);
        Assert.Contains("Container/CandleMold/Mold/Bottle", tools.Single(t => t.Name == "add_recipe_ingredient").Description);
        Assert.Contains("(Container and CandleMold in Candle; Fragrance and EssentialOil in Soap) replace each other",
            tools.Single(t => t.Name == "add_recipe_ingredient").Description);
        Assert.Contains("perBatch", tools.Single(t => t.Name == "list_categories").Description);
        Assert.Contains("whole batch in Tools", tools.Single(t => t.Name == "set_recipe_ingredient_amount").Description);
    }

    [Fact]
    public async Task When_the_candle_categories_are_listed_Then_the_container_has_capacity_and_stays_on_the_checklist()
    {
        await using var mcp = await ConnectAsync();

        var categories = (await Call(mcp, "list_categories", new() { ["line"] = "Candle" })).EnumerateArray().ToList();

        Assert.Equal(["Container", "CandleMold", "Wick", "Wax", "Dye", "CandleFragrance", "Packaging", "Tools"],
            categories.Select(c => c.GetProperty("key").GetString()));
        var container = categories[0];
        Assert.True(container.GetProperty("hasCapacity").GetBoolean());
        Assert.True(container.GetProperty("single").GetBoolean());
        Assert.False(container.GetProperty("amortized").GetBoolean());
        var mold = categories[1];
        Assert.Equal("Форма", mold.GetProperty("label").GetString());
        Assert.True(mold.GetProperty("hasCapacity").GetBoolean());
        Assert.True(mold.GetProperty("amortized").GetBoolean());
        Assert.Equal(["Gram"], categories[3].GetProperty("units").EnumerateArray().Select(u => u.GetString()).Take(1));
    }

    [Fact]
    public async Task When_a_candle_fragrance_is_created_without_a_portion_Then_it_is_saved_with_zero_and_the_category_says_it_is_typed_by_hand()
    {
        await using var mcp = await ConnectAsync();

        var categories = (await Call(mcp, "list_categories", new() { ["line"] = "Candle" })).EnumerateArray().ToList();
        Assert.Equal(
            ["Wax", "Dye", "CandleFragrance"],
            categories.Where(c => c.GetProperty("amountByHand").GetBoolean()).Select(c => c.GetProperty("key").GetString()));
        Assert.False(categories.Single(c => c.GetProperty("key").GetString() == "Wick").GetProperty("amountByHand").GetBoolean());
        Assert.Contains("amountByHand", (await mcp.ListToolsAsync()).Single(t => t.Name == "list_categories").Description);

        var fragrance = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Candle", ["category"] = "CandleFragrance", ["name"] = "Запашка без порції", ["purchasePrice"] = 90, ["purchaseQuantity"] = 100,
        });
        Assert.Equal(0, fragrance.GetProperty("typicalAmount").GetDecimal());
    }

    [Fact]
    public async Task When_a_negative_portion_is_sent_for_a_by_hand_category_Then_the_tool_error_says_so()
    {
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("create_ingredient", new Dictionary<string, object?>
        {
            ["line"] = "Candle", ["category"] = "Wax", ["name"] = "Віск мінус", ["purchasePrice"] = 90, ["purchaseQuantity"] = 100, ["typicalAmount"] = -5,
        });

        Assert.True(result.IsError);
        Assert.Contains("Порція не може бути від’ємною.", string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text)));
    }

    [Fact]
    public async Task When_consumables_are_created_through_mcp_Then_their_cost_is_per_batch_in_every_line()
    {
        await using var mcp = await ConnectAsync();

        foreach (var line in new[] { "Soap", "Perfume", "Candle" })
        {
            var categories = (await Call(mcp, "list_categories", new() { ["line"] = line })).EnumerateArray().ToList();
            var tools = categories.Single(c => c.GetProperty("key").GetString() == "Tools");
            Assert.Equal("Витратні матеріали", tools.GetProperty("label").GetString());
            Assert.True(tools.GetProperty("perBatch").GetBoolean());
            Assert.False(tools.GetProperty("required").GetBoolean());
            Assert.Equal(["Piece", "Pair"], tools.GetProperty("units").EnumerateArray().Select(u => u.GetString()));

            var gloves = await Call(mcp, "create_ingredient", new()
            {
                ["line"] = line, ["category"] = "Tools", ["name"] = "Рукавички MCP " + line, ["unit"] = "Pair", ["typicalAmount"] = 2, ["purchasePrice"] = 250, ["purchaseQuantity"] = 100,
            });
            Assert.Equal("Pair", gloves.GetProperty("unit").GetString());
            var recipe = await Call(mcp, "create_recipe", new() { ["line"] = line, ["name"] = "Витратні " + line, ["batchSize"] = 5 });
            var view = await Call(mcp, "add_recipe_ingredient", new()
            {
                ["recipeId"] = recipe.GetProperty("id").GetString(), ["ingredientId"] = gloves.GetProperty("id").GetString(), ["amount"] = 2,
            });

            Assert.Equal(1, view.GetProperty("costPerPiece").GetDecimal()); // 2 пар × 2,50 грн / 5 шт
            Assert.Equal(1, view.GetProperty("items")[0].GetProperty("cost").GetDecimal());
        }
    }

    [Fact]
    public async Task When_a_candle_is_built_through_mcp_Then_the_container_sets_the_wax_amount_and_the_candle_has_no_weight()
    {
        await using var mcp = await ConnectAsync();
        var jar = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Candle", ["category"] = "Container", ["name"] = "Склянка MCP", ["purchasePrice"] = 38, ["purchaseQuantity"] = 1, ["capacity"] = 170,
        });
        Assert.Equal(1, jar.GetProperty("usesPerItem").GetInt32());
        var wax = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Candle", ["category"] = "Wax", ["name"] = "Віск MCP", ["purchasePrice"] = 390, ["purchaseQuantity"] = 1000, ["typicalAmount"] = 100,
        });
        var recipe = await Call(mcp, "create_recipe", new() { ["line"] = "Candle", ["name"] = "Свічка MCP", ["weight"] = 200 });
        var id = recipe.GetProperty("id").GetString();
        Assert.Equal(JsonValueKind.Null, recipe.GetProperty("weight").ValueKind);

        await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = wax.GetProperty("id").GetString() });
        var view = await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = jar.GetProperty("id").GetString() });

        Assert.Equal(JsonValueKind.Null, view.GetProperty("weight").ValueKind); // a candle has no weight (decision 18)
        Assert.Equal(JsonValueKind.Null, view.GetProperty("weightUnit").ValueKind);
        var waxItem = view.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("category").GetString() == "Wax");
        Assert.Equal(170, waxItem.GetProperty("amount").GetDecimal());
        Assert.Contains("Ґніт", view.GetProperty("missingRequired").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task When_a_candle_has_a_mold_Then_its_cost_is_spread_over_its_uses()
    {
        var http = factory.CreateClient();
        var mold = await http.SaveAsync(TestCatalog.CandleMold(TestCatalog.Unique("Форма MCP"), price: 300));
        var wax = await http.SaveAsync(TestCatalog.Wax(TestCatalog.Unique("Віск MCP")));
        var recipe = await http.SaveAsync(TestCatalog.Recipe(CosmeticLine.Candle, TestCatalog.Unique("Свічка у формі MCP"), new(mold.Id, 1), new(wax.Id, 120)));
        await using var mcp = await ConnectAsync(http);

        var view = await Call(mcp, "get_recipe", new() { ["id"] = recipe.Id.ToString() });

        Assert.Equal(Categories.DefaultMoldUses, mold.UsesPerItem);
        var moldItem = view.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("category").GetString() == "CandleMold");
        Assert.Equal(3, moldItem.GetProperty("cost").GetDecimal()); // 300 грн / 100 uses
    }

    [Fact]
    public async Task When_a_recipe_is_built_through_mcp_Then_the_app_rules_apply()
    {
        await using var mcp = await ConnectAsync();

        var mold = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "Mold", ["name"] = "Форма MCP", ["purchasePrice"] = 200, ["purchaseQuantity"] = 1, ["capacity"] = 110,
        });
        Assert.Equal(100, mold.GetProperty("usesPerItem").GetInt32());
        var soapBase = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "SoapBase", ["name"] = "Основа MCP", ["purchasePrice"] = 400, ["purchaseQuantity"] = 1000, ["typicalAmount"] = 100,
        });
        var recipe = await Call(mcp, "create_recipe", new() { ["line"] = "Soap", ["name"] = "Рецепт MCP" });
        var id = recipe.GetProperty("id").GetString();

        await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = soapBase.GetProperty("id").GetString() });
        var view = await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = mold.GetProperty("id").GetString() });

        // The mold's capacity became the weight and the base amount.
        Assert.Equal(110, view.GetProperty("weight").GetDecimal());
        var baseItem = view.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("category").GetString() == "SoapBase");
        Assert.Equal(110, baseItem.GetProperty("amount").GetDecimal());
        Assert.Equal(46, view.GetProperty("costPerPiece").GetDecimal()); // 110 г × 0,40 + 200 / 100
        Assert.Contains("Барвник", view.GetProperty("missingRequired").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task When_a_soap_has_no_aroma_Then_get_recipe_lists_the_fragrance_or_essential_oil_group_until_one_is_added()
    {
        await using var mcp = await ConnectAsync();

        var categories = (await Call(mcp, "list_categories", new() { ["line"] = "Soap" })).EnumerateArray().ToList();
        var oil = categories.Single(c => c.GetProperty("key").GetString() == "EssentialOil");
        Assert.Equal(["Fragrance", "EssentialOil"], oil.GetProperty("oneOf").EnumerateArray().Select(k => k.GetString()));
        Assert.False(oil.GetProperty("required").GetBoolean());
        Assert.Empty(categories.Single(c => c.GetProperty("key").GetString() == "Mold").GetProperty("oneOf").EnumerateArray());
        var perfume = (await Call(mcp, "list_categories", new() { ["line"] = "Perfume" })).EnumerateArray().ToList();
        Assert.Empty(perfume.Single(c => c.GetProperty("key").GetString() == "Fragrance").GetProperty("oneOf").EnumerateArray());
        Assert.Contains("oneOf", (await mcp.ListToolsAsync()).Single(t => t.Name == "list_categories").Description);

        var recipe = await Call(mcp, "create_recipe", new() { ["line"] = "Soap", ["name"] = "Без запаху MCP" });
        var id = recipe.GetProperty("id").GetString();
        var view = await Call(mcp, "get_recipe", new() { ["id"] = id });
        Assert.Equal(["Форма", "Основа", "Барвник", "Запашка або ефірна олія", "Пакування"],
            view.GetProperty("missingRequired").EnumerateArray().Select(e => e.GetString()));

        var mint = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "EssentialOil", ["name"] = "М’ята MCP", ["purchasePrice"] = 120, ["purchaseQuantity"] = 10, ["typicalAmount"] = 5,
        });
        view = await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = mint.GetProperty("id").GetString() });

        Assert.Equal(["Форма", "Основа", "Барвник", "Пакування"], view.GetProperty("missingRequired").EnumerateArray().Select(e => e.GetString()));
    }

    [Fact]
    public async Task When_an_hourly_rate_is_set_Then_mcp_costs_include_labour()
    {
        var http = factory.CreateClient();
        var settings = (await http.GetFromJsonAsync<SettingsDto>("/api/settings"))!;
        await using var mcp = await ConnectAsync();
        var oil = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "EssentialOil", ["name"] = "Олія MCP робота", ["purchasePrice"] = 200, ["purchaseQuantity"] = 10, ["typicalAmount"] = 10,
        });
        var recipe = await Call(mcp, "create_recipe", new() { ["line"] = "Soap", ["name"] = "Робота MCP", ["timeMinutes"] = 60, ["batchSize"] = 4 });
        var id = recipe.GetProperty("id").GetString()!;
        await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = oil.GetProperty("id").GetString(), ["amount"] = 10 });
        var put = await http.PutAsJsonAsync("/api/settings", settings with { HourlyRate = 120 });
        put.EnsureSuccessStatusCode();
        try
        {
            var view = await Call(mcp, "get_recipe", new() { ["id"] = id });

            Assert.Equal(30, view.GetProperty("labourPerPiece").GetDecimal()); // 120 грн/год × 1 год / 4 шт
            var materials = view.GetProperty("materialsPerPiece").GetDecimal();
            Assert.Equal(materials + 30, view.GetProperty("costPerPiece").GetDecimal());
            Assert.Equal((materials + 30) * 4, view.GetProperty("costPerBatch").GetDecimal());
            var summary = (await Call(mcp, "list_recipes", new() { ["line"] = "Soap", ["search"] = "Робота MCP" })).EnumerateArray().Single();
            Assert.Equal(30, summary.GetProperty("labourPerPiece").GetDecimal());
        }
        finally
        {
            var current = (await http.GetFromJsonAsync<SettingsDto>("/api/settings"))!;
            await http.PutAsJsonAsync("/api/settings", current with { HourlyRate = settings.HourlyRate });
        }
    }

    [Fact]
    public async Task When_recipes_are_viewed_through_mcp_Then_drafts_and_the_last_batch_are_shown()
    {
        await using var mcp = await ConnectAsync();
        var oil = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "EssentialOil", ["name"] = "Олія MCP партія", ["purchasePrice"] = 200, ["purchaseQuantity"] = 10, ["typicalAmount"] = 10,
        });
        var recipe = await Call(mcp, "create_recipe", new() { ["line"] = "Soap", ["name"] = "Партія MCP", ["batchSize"] = 3 });
        var id = recipe.GetProperty("id").GetString()!;
        Assert.True(recipe.GetProperty("isDraft").GetBoolean());
        Assert.Equal(3, recipe.GetProperty("batchSize").GetInt32());
        await Call(mcp, "add_recipe_ingredient", new() { ["recipeId"] = id, ["ingredientId"] = oil.GetProperty("id").GetString(), ["amount"] = 10 });

        var res = await factory.CreateClient().PutAsJsonAsync($"/api/recipes/{id}/batches/{Guid.CreateVersion7()}", new BatchRequest(5));
        res.EnsureSuccessStatusCode();
        var view = await Call(mcp, "get_recipe", new() { ["id"] = id });

        Assert.False(view.GetProperty("isDraft").GetBoolean());
        Assert.Equal(5, view.GetProperty("lastBatchPieces").GetInt32());
        Assert.Equal(5, view.GetProperty("batchSize").GetInt32());
        Assert.Equal(view.GetProperty("costPerPiece").GetDecimal() * 5, view.GetProperty("costPerBatch").GetDecimal());
        var summary = (await Call(mcp, "list_recipes", new() { ["line"] = "Soap", ["search"] = "Партія MCP" })).EnumerateArray().Single();
        Assert.False(summary.GetProperty("isDraft").GetBoolean());
        Assert.Equal(JsonValueKind.String, summary.GetProperty("lastBrewedAt").ValueKind);
    }

    [Fact]
    public async Task When_update_recipe_is_listed_Then_it_takes_no_batch_size()
    {
        await using var mcp = await ConnectAsync();

        var tool = (await mcp.ListToolsAsync()).Single(t => t.Name == "update_recipe");

        Assert.False(tool.JsonSchema.GetProperty("properties").TryGetProperty("batchSize", out _));
    }

    [Fact]
    public async Task When_a_colour_is_given_through_mcp_Then_it_is_saved_kept_on_update_and_cleared_with_none()
    {
        await using var mcp = await ConnectAsync();
        var created = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = "Барвник MCP колір", ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3,
            ["color"] = "#8e6ad8",
        });
        var id = created.GetProperty("id").GetString();
        Assert.Equal("#8E6AD8", created.GetProperty("color").GetString());

        var renamed = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["name"] = "Барвник MCP колір 2" });
        Assert.Equal("#8E6AD8", renamed.GetProperty("color").GetString());

        var changed = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["color"] = "#E39BC4" });
        Assert.Equal("#E39BC4", changed.GetProperty("color").GetString());

        var cleared = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["color"] = "none" });
        Assert.Equal(JsonValueKind.Null, cleared.GetProperty("color").ValueKind);
    }

    [Fact]
    public async Task When_the_stock_is_given_through_mcp_Then_it_defaults_to_in_stock_is_kept_on_update_and_filters_the_list()
    {
        await using var mcp = await ConnectAsync();
        var plain = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = "Барвник MCP наявність", ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3,
        });
        var ordered = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = "Барвник MCP замовити", ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3,
            ["stock"] = "ToOrder",
        });
        Assert.Equal("InStock", plain.GetProperty("stock").GetString());
        Assert.Equal("ToOrder", ordered.GetProperty("stock").GetString());
        Assert.False(plain.TryGetProperty("inStock", out _));
        var id = ordered.GetProperty("id").GetString();

        var renamed = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["name"] = "Барвник MCP замовити 2" });
        Assert.Equal("ToOrder", renamed.GetProperty("stock").GetString());
        var orderable = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["stock"] = "Orderable" });
        Assert.Equal("Orderable", orderable.GetProperty("stock").GetString());

        var listed = await mcp.CallToolAsync("list_ingredients", new Dictionary<string, object?> { ["line"] = "Soap", ["category"] = "Pigment", ["stock"] = "Orderable" });
        Assert.Contains("Барвник MCP замовити 2", string.Join(" ", listed.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(c => c.Text)));
        Assert.DoesNotContain("Барвник MCP наявність", string.Join(" ", listed.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(c => c.Text)));
    }

    [Fact]
    public async Task When_an_ingredient_is_created_through_mcp_Then_it_has_one_own_chosen_pack_and_updates_change_that_pack()
    {
        await using var mcp = await ConnectAsync();
        var created = await Call(mcp, "create_ingredient", new()
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = "Барвник MCP фасовка", ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3,
        });
        var id = created.GetProperty("id").GetString();

        var pack = Assert.Single(created.GetProperty("packs").EnumerateArray());
        Assert.True(pack.GetProperty("chosen").GetBoolean());
        Assert.Equal(10, pack.GetProperty("quantity").GetDecimal());
        Assert.Equal(90, pack.GetProperty("price").GetDecimal());
        Assert.Equal(JsonValueKind.Null, pack.GetProperty("site").ValueKind);
        Assert.False(created.TryGetProperty("purchasePrice", out _));

        var repriced = await Call(mcp, "update_ingredient", new() { ["id"] = id, ["purchasePrice"] = 120 });
        Assert.Equal(120, Assert.Single(repriced.GetProperty("packs").EnumerateArray()).GetProperty("price").GetDecimal());
        Assert.Equal(0.6m, repriced.GetProperty("unitPrice").GetDecimal()); // 120 грн / (10 мл × 20 крап)
    }

    [Fact]
    public async Task When_an_ingredient_with_a_site_pack_is_edited_through_mcp_Then_the_source_shows_and_repricing_the_own_chosen_pack_leaves_it_alone()
    {
        var http = factory.CreateClient();
        var oil = TestCatalog.Fragrance(name: TestCatalog.Unique("Запашка MCP сайт")) with
        {
            Packs =
            [
                new(Guid.CreateVersion7(), 10, 45, false, new PackSourceDto("aromasoap.com.ua", "https://www.aromasoap.com.ua/ua/x.html", DateTimeOffset.Parse("2026-09-29T00:00:00Z"))),
                new(Guid.CreateVersion7(), 50, 165, true),
            ],
        };
        await http.SaveAsync(oil);
        await using var mcp = await ConnectAsync(http);

        var renamed = await Call(mcp, "update_ingredient", new() { ["id"] = oil.Id.ToString(), ["name"] = oil.Name + " 2" });
        var packs = renamed.GetProperty("packs").EnumerateArray().ToList();
        Assert.Equal("aromasoap.com.ua", packs[0].GetProperty("site").GetString());
        Assert.Equal("https://www.aromasoap.com.ua/ua/x.html", packs[0].GetProperty("url").GetString());

        // The chosen pack is the own one: changing its price leaves the site pack alone.
        var repriced = await Call(mcp, "update_ingredient", new() { ["id"] = oil.Id.ToString(), ["purchasePrice"] = 170 });
        packs = repriced.GetProperty("packs").EnumerateArray().ToList();
        Assert.Equal("aromasoap.com.ua", packs[0].GetProperty("site").GetString());
        Assert.Equal(170, packs[1].GetProperty("price").GetDecimal());
    }

    [Fact]
    public async Task When_the_chosen_site_pack_is_repriced_through_mcp_Then_its_source_is_cleared()
    {
        var http = factory.CreateClient();
        var oil = TestCatalog.Fragrance(name: TestCatalog.Unique("Запашка MCP ціна")) with
        {
            Packs = [new(Guid.CreateVersion7(), 10, 45, true, new PackSourceDto("aromasoap.com.ua", "https://www.aromasoap.com.ua/ua/x.html", DateTimeOffset.Parse("2026-09-29T00:00:00Z")))],
        };
        await http.SaveAsync(oil);
        await using var mcp = await ConnectAsync(http);

        var repriced = await Call(mcp, "update_ingredient", new() { ["id"] = oil.Id.ToString(), ["purchasePrice"] = 60 });

        var pack = Assert.Single(repriced.GetProperty("packs").EnumerateArray());
        Assert.Equal(60, pack.GetProperty("price").GetDecimal());
        Assert.Equal(JsonValueKind.Null, pack.GetProperty("site").ValueKind);
        Assert.Equal(JsonValueKind.Null, pack.GetProperty("url").ValueKind);
    }

    [Fact]
    public async Task When_create_gets_a_padded_or_none_colour_Then_it_is_trimmed_or_means_no_colour()
    {
        await using var mcp = await ConnectAsync();
        Dictionary<string, object?> Args(string name, string color) => new()
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = name, ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3, ["color"] = color,
        };

        var padded = await Call(mcp, "create_ingredient", Args("Барвник MCP пробіли", " #e39bc4 "));
        var none = await Call(mcp, "create_ingredient", Args("Барвник MCP none", "NONE"));

        Assert.Equal("#E39BC4", padded.GetProperty("color").GetString());
        Assert.Equal(JsonValueKind.Null, none.GetProperty("color").ValueKind);
    }

    [Fact]
    public async Task When_an_invalid_colour_is_given_through_mcp_Then_the_error_is_readable()
    {
        await using var mcp = await ConnectAsync();

        var malformed = await mcp.CallToolAsync("create_ingredient", new Dictionary<string, object?>
        {
            ["line"] = "Soap", ["category"] = "Pigment", ["name"] = "Погана", ["purchasePrice"] = 90, ["purchaseQuantity"] = 10, ["typicalAmount"] = 3, ["color"] = "violet",
        });
        var mold = await mcp.CallToolAsync("create_ingredient", new Dictionary<string, object?>
        {
            ["line"] = "Soap", ["category"] = "Mold", ["name"] = "Форма з кольором", ["purchasePrice"] = 90, ["purchaseQuantity"] = 1, ["capacity"] = 100, ["color"] = "#AABBCC",
        });

        Assert.True(malformed.IsError);
        Assert.Contains("#RRGGBB", string.Concat(malformed.Content.OfType<TextContentBlock>().Select(t => t.Text)));
        Assert.True(mold.IsError);
        Assert.Contains("не має кольору", string.Concat(mold.Content.OfType<TextContentBlock>().Select(t => t.Text)));
    }

    [Fact]
    public async Task When_tools_are_described_Then_the_colour_palette_and_categories_are_listed()
    {
        await using var mcp = await ConnectAsync();

        var tools = await mcp.ListToolsAsync();
        var create = tools.Single(t => t.Name == "create_ingredient").JsonSchema.GetProperty("properties").GetProperty("color").GetProperty("description").GetString();
        var update = tools.Single(t => t.Name == "update_ingredient").JsonSchema.GetProperty("properties").GetProperty("color").GetProperty("description").GetString();

        Assert.Contains("Wax", create);
        Assert.Contains("Білий #F7F4F0", create);
        Assert.Contains("\"none\"", update);
    }

    [Fact]
    public async Task When_an_edit_is_invalid_Then_the_tool_error_is_readable_by_the_assistant()
    {
        await using var mcp = await ConnectAsync();

        var result = await mcp.CallToolAsync("create_recipe", new Dictionary<string, object?> { ["line"] = "Soap", ["name"] = " " });

        Assert.True(result.IsError);
        Assert.Contains("Вкажіть назву.", string.Concat(result.Content.OfType<TextContentBlock>().Select(t => t.Text)));
    }

    [Fact]
    public async Task When_no_api_key_is_set_Then_mcp_stays_off_unless_anonymous_is_allowed()
    {
        using var locked = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:AllowAnonymous", "false"));

        var res = await locked.CreateClient().PostAsync("/mcp", new StringContent("{}"));

        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }

    [Fact]
    public async Task When_an_api_key_is_configured_Then_only_requests_with_it_get_in()
    {
        using var secured = factory.WithWebHostBuilder(b => b.UseSetting("Mcp:ApiKey", "secret"));

        var anonymous = await secured.CreateClient().PostAsync("/mcp", new StringContent("{}"));
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var http = secured.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "secret");
        await using var mcp = await ConnectAsync(http);
        Assert.NotEmpty(await mcp.ListToolsAsync());
    }
}
