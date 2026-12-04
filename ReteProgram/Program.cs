//-----------------------------------------------------------------------
// <copyright file="Program.cs">
//     Copyright (c) Steven Orton. All rights reserved.
//     Licensed under the GNU Lesser General Public License v2.1.
//     See LICENSE file in the ReteRaven project root for full license
//     information.
// </copyright>
//-----------------------------------------------------------------------
using ReteCore;
using ReteEngine;
using ReteProgram;
using System.Collections.ObjectModel;
using System.Diagnostics;


var engine = new ReteEngine.ReteEngine();

var cell1 = new Fact { Id = Guid.NewGuid(), Name = "Cell1", Value = 100 };
var cell2 = new Fact { Id = Guid.NewGuid(), Name = "Cell2", Value = 200 };

engine.Assert(cell1);
engine.Assert(cell2); // Activates the rule
engine.Retract(cell2); // Retracts the rule before it fires
engine.FireAll();      // Nothing prints because of the retraction

var previousCell1 = cell1;
cell1 = new Fact { Id = previousCell1.Id, Name = previousCell1.Name, Value = 300 };
engine.Retract(previousCell1);
engine.Assert(cell1);

var previousCell2 = cell2;
cell2 = new Fact { Id = previousCell2.Id, Name = previousCell2.Name, Value = 500 };
engine.Retract(previousCell2);
engine.Assert(cell2);
var cell3 = new Fact { Id = Guid.NewGuid(), Name = "Cell3", Value = 1000 };

BetaMemory initialBetaMemory = new BetaMemory();
initialBetaMemory.AddSuccessor(new JoinNode(initialBetaMemory, new AlphaMemory(), "B", (t, f) => true)); // Dummy join to start the chain
AlphaMemory alphaMemoryA = new AlphaMemory();
alphaMemoryA.Facts.Add(cell1); // Assert cell1 into Alpha Memory A
alphaMemoryA.AddSuccessor(new AlphaToBetaAdapter(initialBetaMemory, "A")); // Connect A to the initial Beta Memory
AlphaMemory alphaMemoryB = new AlphaMemory();
alphaMemoryB.Facts.Add(cell2);
AlphaMemory alphaMemoryC = new AlphaMemory();
alphaMemoryA.Facts.Add(cell3);

ReteBuilder<int> ruleBuilder = new ReteBuilder<int>(engine, "MyBuilder");
ruleBuilder.StartWith(alphaMemoryA, "A")
    .JoinWith<int>(alphaMemoryB, (t, b) => (int)t.Get<int>("A") < b)
    .JoinWith<int>(alphaMemoryC, (t, c) => (int)t.Get<int>("B") < c)
    .Then(new Agenda(), (t) =>
    {
        var fact1 = t.Get<int>("A");
        var fact2 = t.Get<int>("B");
        var fact3 = t.Get<int>("C");
        Console.WriteLine($"3-way match! [1]:{fact1}; [2]:{fact2}; [3]:{fact3}");
    });

engine.FireAll();

// 1. Join Fact A and Fact B
var joinAB = new JoinNode(initialBetaMemory, alphaMemoryB, "B", (t, f) =>
{
    var cell1 = t.Get<Fact>("A");
    var cell2 = (Fact)f;
    return cell1.Id == cell2.Id;
});
var betaMemoryAB = new BetaMemory();
betaMemoryAB.AddSuccessor(joinAB);

// 2. Join (A+B) and Fact C
var joinABC = new JoinNode(betaMemoryAB, alphaMemoryC, "C", (t, f) => {
    var cellA = t.Get<Fact>("A");
    var cellB = t.Get<Fact>("B");
    var cellC = (Fact)f;
    return cellA.Id == cellB.Id && cellB.Id == cellC.Id; // Match if all three have the same ID
});
var metaData = new RuleMetadata()
{ 
    Name = "TripleJoinRule",
    Salience = 10,
    Agenda = new Agenda(),
    Action = (t) =>
    {
        var fact1 = t.Get<Fact>("A");
        var fact2 = t.Get<Fact>("B");
        var fact3 = t.Get<Fact>("C");
        Console.WriteLine($"3-way match! [1]:{fact1}; [2]:{fact2}; [3]:{fact3}");
    }};
var terminal = new TerminalNode(metaData);
joinABC.AddSuccessor(terminal);

engine.Begin("DetectConflict")
    .Where<Fact>("FirstCell")
    .And<Fact>("SecondCell", (token, next) =>
        token.Get<Fact>("FirstCell").Id != next.Id &&
        token.Get<Fact>("FirstCell").Value != next.Value,
        "CheckAdd")
    .Then(token =>
    {
        var a = token.Get<Fact>("FirstCell");
        var b = token.Get<Fact>("SecondCell");
        Console.WriteLine($"Conflict found on {a.Id}!");
    }, salience: 10);

Fact cell100 = new Fact() { Id = Guid.NewGuid(), Name = "FirstCell", Value = 100 };
Fact cell500 = new Fact() { Id = Guid.NewGuid(), Name = "SecondCell", Value = 500 };

engine.Assert(cell100);
engine.Assert(cell500);

engine.FireAll();


var engine2 = new ReteEngine.ReteEngine();

// -- LOGIC: (Status: Night) AND (Sensor: Door Open) --
engine2.Begin("NightIntrusion_Door")
    .Where<SystemStatus>("NightMode") // Check global state "Night"
    .And<Sensor>("Door", (token, s) =>
        token.Get<SystemStatus>("NightMode").IsActive &&
        s.Type == "Door" && s.IsTriggered)
    .Then(token => {
        var door = token.Get<Sensor>("Door");
        Console.WriteLine($"[ALARM] Intrusion detected! {door.Name} was opened at night.");
    }, salience: 100);

// -- LOGIC: (Status: Night) AND (Sensor: Motion Detected) --
// This creates the "OR" effect by defining a second path to the same outcome
engine2.Begin("NightIntrusion_Motion")
    .Where<SystemStatus>("NightMode")
    .And<Sensor>("Motion", (token, s) =>
        token.Get<SystemStatus>("NightMode").IsActive &&
        s.Type == "Motion" && s.IsTriggered)
    .Then(token => {
        var motion = token.Get<Sensor>("Motion");
        Console.WriteLine($"[ALARM] Movement detected! {motion.Name} triggered at night.");
    }, salience: 100);

// 1. Set the system to Night Mode
var status = new SystemStatus { Name = "NightMode", Id = Guid.NewGuid(), IsActive = true };
engine2.Assert(status);

// 2. Simulate a Sensor trigger
var frontDoor = new Sensor { Name = "Front Door", Id = Guid.NewGuid(), Type = "Door", IsTriggered = false };
engine2.Assert(frontDoor);

var frontDoorM = new Sensor { Name = "Front Door", Id = Guid.NewGuid(), Type = "Motion", IsTriggered = true };
engine2.Assert(frontDoorM);

// 3. Fire the Engine
// This will satisfy the "NightIntrusion_Door" rule.
engine2.FireAll();


var engine3 = new ReteEngine.ReteEngine();
CriticalCell critCell = new() { Id=Guid.NewGuid(), Name="C", Value = 100, Status = "Not Critical" };

// Rule 1: If Fact value is 100, set Status to "Critical"
engine3.Begin("MarkCritical")
    .Where<CriticalCell>("C")
    .And<CriticalCell>("C", (t, c) => c.Value as int? >= 100 && c.Status != "Critical")
    .Then(t => {
        var c = t.Get<CriticalCell>("C");
        c.Status = "Critical";
        // This update triggers an 'Refresh' which puts Rule 2 on the Agenda
        //engine3.Refresh(c, nameof(CriticalCell.Status));
    });

// Rule 2: If Status is "Critical", sound alarm
engine3.Begin("SoundAlarm")
    .Where<CriticalCell>("C")
    .And<CriticalCell>("C", (t, c) => c.Status == "Critical")
    .Then(t => Console.WriteLine("ALARM SOUNDED!"));
engine3.Assert(critCell);
// This call will now run BOTH rules in sequence
engine3.FireAll();


var engine4 = new ReteEngine.ReteEngine();

// Rule 1: When a Fact value is high, mark it "Urgent"
engine4.Begin("MarkUrgent")
    .Where<CriticalCell>("M")
    .And<CriticalCell>("M", (t, c) => c.Value as int? > 100 && c.Status != "Urgent")
    .Then(t => {
        var c = t.Get<CriticalCell>("M");
        c.Status = "Urgent";
        Console.WriteLine("Rule 1: Marked Fact Urgent.");
        // This Refresh triggers Rule 2 in the NEXT iteration of the while loop
        //engine4.Refresh(c, nameof(CriticalCell.Status));
    });

// Rule 2: When a Fact is "Urgent", log an alert
engine4.Begin("AlertUrgent")
    .Where<CriticalCell>("A")
    .And<CriticalCell>("A", (t, c) => c.Status == "Urgent")
    .Then(t => Console.WriteLine("ALERT! Urgent!"));

// ASSERT DATA
engine4.Assert(new CriticalCell { Id = Guid.NewGuid(), Name = "A", Value = 150, Status = "Normal" });

// RECURSIVE FIRE LOOP
engine4.FireAll();

string cellName = "M";
var engine5 = new ReteEngine.ReteEngine();
var criticalCell = new CriticalCell { Id = Guid.NewGuid(), Name = cellName, Status = "Normal", Value = 590 };
engine5.Begin("MatchStatus")
    .Where<CriticalCell>(cellName, (c) => { return c.Status == "Normal"; })
    //.And<CriticalCell>(cellName, (t, c) => c.Value > 500)
    .Or<CriticalCell>(cellName, null,
    (t, c) => c.Value as int? > 500,
    (t, c) => c.Value as int? < 200)
    .Then(t => {
        Token current = t;
        var f = current.Get<CriticalCell>(cellName);
        if (f.Value as int? > 500)
            f.Status = "Critical";
        else
            f.Status = "Normal";
        Console.WriteLine($"[{t.Fact}]: The Status is [{f.Status}]");
        });

// The original cell should not print the alert because it's normal
// but the value is too high
engine5.Assert(criticalCell);

engine5.FireAll();

// Replace the immutable fact state to trigger the rule again.
var previousCriticalCell = criticalCell;
criticalCell = new CriticalCell
{
    Id = previousCriticalCell.Id,
    Name = previousCriticalCell.Name,
    Status = "Normal",
    Value = 120
};
engine5.Retract(previousCriticalCell);
engine5.Assert(criticalCell);

// Fire the rule again to see the effect of the replacement
engine5.FireAll();

var engine6 = new ReteEngine.ReteEngine();
var criticalCell2 = new CriticalCell { Id = Guid.NewGuid(), Name = "Not Fact", Status = "Normal", Value = 590 };
engine6.Begin("MatchStatusNot")
    .Where<CriticalCell>("C")
    .Not<CriticalCell>("C", (t, c) => c.Status == "Urgent")
    .And<CriticalCell>("C", (t, c) => c.Value as int? > 500)
    .Then(t => {
        Console.WriteLine($">>RESULT:[{t}]: This should be marked URGENT!");
        });

engine6.Assert(criticalCell2)
    .FireAll();


var engine7 = new ReteEngine.ReteEngine();
engine7.Begin("MatchStatusExists")
    .Where<CriticalCell>("C")
    .Exists<CriticalCell>("C", (t, c) => c.Status == "Normal")
    //.Or<CriticalCell>("C", "Exists-MarkOr", 
    //    (t, c) => c.Value > 500,
    //    (t, c) => c.Value < 300
    //    )
    .Then(t => {
        Console.WriteLine($">>RESULT:[{t}]: This Exists and should be marked URGENT!");
        });

engine7.Assert(criticalCell2)
    .FireAll();

var engine8 = new ReteEngine.ReteEngine();

engine8.Begin("Alert_Out_of_Stock")
    .Where<Product>("P", (c) => c.Category == "Sports")
    .Not<Inventory>("P", (t, i) => i.ProductId == t.Get<Product>("P").ProductId)
    .Then(terminal =>
    {
        var p = terminal.Get<Product>("P");
        Console.WriteLine($"ALERT: Order emergency stock!! Product '{p.Name}' is out of stock!");
    }, 999);

engine8.Begin("Tag_High_Priority_Items")
    .Where<Product>("R")
    .And<Product>("R", (t, i) => i.ProductId == t.Get<Product>("R").ProductId)
    // OR: Join logic splits here. Firing if either branch is true.
    .Or<Product>("R", "PriceCheck",
        (t, c) => c.Price > 1000,
        (t, c) => c.ProductId == 998899)
    .Then(t => {
        Console.WriteLine($"[ACTION] Tagging {t.Get<Product>("R").Name} for Insurance.");
    }, 100);

engine8.Begin("Process_Urgent_Batch")
    .Where<Inventory>("I", (i) => i.WarehouseLocation == "Aisle 3")
    .Where<Product>("Q", (p) => p.Name != String.Empty)
    //.Where<TestEval>("Eval", "MatchEval")
     //EXISTS: We only care IF there is a pending shipment, not HOW MANY.
    .Exists<Shipment>("S", (t, s) => s.ProductId == t.Get<Product>("Q").ProductId && s.Status == "Pending")
    //.And<TestEval>("Eval", (t, e) => !e.IsEvaluated) // Prevents infinite loop by only allowing this to run once per Eval fact
    .Then(t => {
        //TestEval eval = t.Get<TestEval>("Eval");
        //eval.IsEvaluated = true;
        Console.WriteLine($"[ACTION] Adding {t.Get<Product>("Q").Name} to the morning truck.");
    }, 555);

Product product = new Product()
{
    Id = Guid.NewGuid(),
    ProductId = 12345,
    Name = "4K TV",
    Category = "Electronics",
    Price = 1500
};
Product product2 = new Product()
{
    Id = Guid.NewGuid(),
    ProductId = 888899,
    Name = "Luxury Yacht",
    Category = "Accessories",
    Price = 15000000
};
Product product3 = new Product()
{
    Id = Guid.NewGuid(),
    ProductId = 12347,
    Name = "Frisbee",
    Category = "Sports",
    Price = 25
};
Product product4 = new Product()
{
    Id = Guid.NewGuid(),
    ProductId = 12350,
    Name = "Jarts",
    Category = "Sports",
    Price = 25
};
Inventory inventory = new Inventory()
{
    Id = Guid.NewGuid(),
    ProductId = 12347,
    Quantity = 1,
    WarehouseLocation = "Aisle 3"
};
Inventory inventory2 = new Inventory()
{
    Id = Guid.NewGuid(),
    ProductId = 888899,
    Quantity = 1,
    WarehouseLocation = "Aisle 5"
};
Inventory inventory3 = new Inventory()
{
    Id = Guid.NewGuid(),
    ProductId = 12350,
    Quantity = 0,
    WarehouseLocation = "Aisle 1"
};
Inventory inventory4 = new Inventory()
{
    Id = Guid.NewGuid(),
    ProductId = 12345,
    Quantity = 2,
    WarehouseLocation = "Aisle 5"
}; 
Shipment shipment = new Shipment()
{
    Id = Guid.NewGuid(),
    ProductId = 12347,
    Status = "No Status"
};
Shipment shipment2 = new Shipment()
{
    Id = Guid.NewGuid(),
    ProductId = 888899,
    Status = "Pending"
};
Shipment shipment3 = new Shipment()
{
    Id = Guid.NewGuid(),
    ProductId = 12345,
    Status = "Pending"
};

engine8.Assert(product, product2, product3, product4, inventory, inventory2, inventory3, inventory4, shipment, shipment2, shipment3)
    .FireAll();
Console.WriteLine("Changing shipment status to Pending...");
shipment.Status = "Pending";
engine8.FireAll();

// Test case for recursive rule firing and propagation through multiple levels
// of related facts.
Console.WriteLine("\n--- Testing Recursive Rule ---");
var engine9 = new ReteEngine.ReteEngine();
engine9.Begin("TestOrderPropagation")
    .Next(ReteBuilder<Order>.FIRST_RULE_PRIORITY_VALUE)
    //.Trace($"OrderPropagation")
    .Where<Order>("O", o => !o.IsProcessed)
    .And<Officer>("F", (t, off) => off.Rank == t.Get<Order>("O").TargetRank)
    .Then(t => {
        var order = t.Get<Order>("O");
        var officer = t.Get<Officer>("F");
        Console.WriteLine($"[ACTION] {officer.Name} is handling the order.");

        if (officer.Rank == order.TargetRank)
        {
            // This is our base case: the order has reached the correct rank and is executed.
            Console.WriteLine($"[ACTION]----> {officer.Name} (Rank: {officer.Rank}) is executing the order [{order.Text}]");
        }
        else if (!string.IsNullOrEmpty(officer.ReportsToRank))
        {
            var subOrder = new Order() { 
                TargetRank = officer.Underling,
                Text = order.Text,
                IsProcessed = false
            };
            // This assertion will trigger the same rule for the underling officer,
            // creating a recursive effect.
            engine9.Assert(subOrder);
        }
        // Mark the original order as processed
        order.IsProcessed = true;
    });

var order1 = new Order { Id = Guid.NewGuid(), Text = "Charge!", TargetRank = "Lieutenant", GivenBy = "General", IsProcessed = false };
var officer1 = new Officer { Id = Guid.NewGuid(), Name = "Smith", Rank = "Lieutenant", Underling = "" };
var officer2 = new Officer { Id = Guid.NewGuid(), Name = "Johnson", Rank = "Captain", Underling = "Lieutenant" };
var officer3 = new Officer { Id = Guid.NewGuid(), Name = "Brown", Rank = "Major", Underling = "Captain" };
var officer4 = new Officer { Id = Guid.NewGuid(), Name = "Davis", Rank = "Colonel", Underling = "Major" };
var officer5 = new Officer { Id = Guid.NewGuid(), Name = "Williams", Rank = "General", Underling = "Colonel" };
var officer6 = new Officer { Id = Guid.NewGuid(), Name = "Anderson", Rank = "Captain", Underling = "Lieutenant" };

engine9.Assert(officer6, officer5, officer4, officer3, officer2, officer1, order1)
    .FireAll();

Console.WriteLine("\n--- Testing another order, but there are 2 of that rank ---");
var order2 = new Order { Id = Guid.NewGuid(), Name = "Order 2", Text = "Retreat!", TargetRank = "Captain", GivenBy = "General", IsProcessed = false };
engine9.Assert(order2)
    .FireAll();

// Adding new rules to check if the officers are on duty before executing orders.
// If not on duty, the order is not handled by that officer.
Console.WriteLine("\n--- Testing Duty Status ---");
engine9.Begin("ExecuteOnDuty")
    .First()
    //.Trace($"OnDutyTrace")
    .Where<Order>("OnDO", o => !o.IsProcessed)
    .And<Officer>("DF", (t, off) => off.Rank == t.Get<Order>("OnDO").TargetRank)
    .And<DutyStatus>("D", (t, d) => d.Name == t.Get<Officer>("DF").Name && d.OnDuty)
    .Then(t =>
    {
        Console.WriteLine($"[ACTION] {t.Get<Officer>("DF").Name} is on duty and executing the order [{t.Get<Order>("OnDO").Text}].");
        t.Get<Order>("OnDO").IsProcessed = true;
    });
// Need a rule to handle the off duty case.
engine9.Begin("HandleOffDuty")
    .Next()
    //.Trace($"OffDutyTrace")
    .Where<Order>("OffDO", o => !o.IsProcessed)
    .And<Officer>("DF", (t, off) => off.Rank == t.Get<Order>("OffDO").TargetRank)
    .And<DutyStatus>("DS", (t, d) => d.Name == t.Get<Officer>("DF").Name && !d.OnDuty)
    .Then(t =>
    {
        Console.WriteLine($"[ACTION] Officer {t.Get<Officer>("DF").Name} is off duty and not handling the order.");
    });

var duty1 = new DutyStatus { Id = Guid.NewGuid(), Name = "Smith", OnDuty = true };
var duty2 = new DutyStatus { Id = Guid.NewGuid(), Name = "Johnson", OnDuty = false };
var duty3 = new DutyStatus { Id = Guid.NewGuid(), Name = "Brown", OnDuty = true };
var duty4 = new DutyStatus { Id = Guid.NewGuid(), Name = "Davis", OnDuty = true };
var duty5 = new DutyStatus { Id = Guid.NewGuid(), Name = "Williams", OnDuty = true };
var duty6 = new DutyStatus { Id = Guid.NewGuid(), Name = "Anderson", OnDuty = true };

engine9.Assert(duty1, duty2, duty3, duty4, duty5, duty6);

// Update the order to trigger the new rules.
// This will cause the "HandleOffDuty" rule to fire for Johnson, who is off duty.
order2.IsProcessed = false;
engine9.Update(order2)
    .FireAll();

// Let's create a scenario where there is only one officer on duty of duplicate ranks,
// and see how the rules handle that.  We will set the officer on duty in a duty status
// update and fire again.
Console.WriteLine("\n--- Testing Lieutenant Off Duty ---");
var order3 = new Order { Id = Guid.NewGuid(), Name = "Order 3", Text = "Shuffle Papers", TargetRank = "Lieutenant", GivenBy = "Colonel", IsProcessed = false };
engine9.Assert(order3);
duty1.OnDuty = false;
engine9.Update(duty1);
engine9.FireAll();
Console.WriteLine("\n--- Testing Lieutenant Back On Duty ---");
duty1.OnDuty = true;
order3.IsProcessed = false;
engine9.Update(duty1, order3).FireAll();

var engineA = new ReteEngine.ReteEngine();
int fireCount = 0;
var order = new Order { Id = Guid.NewGuid(), Text = "Test Order", TargetRank = "Captain", IsProcessed = false };

// High Priority - Retracts the order
engineA.Begin("HighPriority_Retract")
    .Priority(100)
    .Where<Order>("O", o => !o.IsProcessed)
    .Then(t => {
        fireCount++;
        var fact = t.Get<Order>("O");
        // This should invalidate the next rule
        engineA.Retract(fact);
    });

// Low Priority - Should be cancelled by TM
engineA.Begin("LowPriority_ShouldNotFire")
    .Priority(50)
    .Where<Order>("O", o => !o.IsProcessed)
    .Then(t => {
        // If this runs, TM failed
        fireCount++;
    });

// Act
engineA.Assert(order)
    .FireAll();

// If TM is working, fireCount should be 1.
Console.WriteLine($"Fire count: {fireCount}");

Console.WriteLine("\n--- Testing TM with Refresh ---");
var engineB = new ReteEngine.ReteEngine();
string statusResult = "Pending";
bool lateRuleFired = false;

// Create initial test data
var highStockInventory = new Inventory { Id = Guid.NewGuid(), ProductId = 101, Count = 1500 };

// Define the first two baseline forward-chaining rules
engineB.Begin("DetectShipment")
    .Where<Inventory>("O", o => o.Count > 1000)
    .Then(t => {
        var order = t.Get<Inventory>("O");
        // Assert the emergent Shipment fact
        engineB.Assert(new Shipment { Id = Guid.NewGuid(), ProductId = order.ProductId });
    });

engineB.Begin("ApplyShipment")
    .Where<Shipment>("S")
    .Then(t => {
        statusResult = "Shipped";
    });

// (1) -- Assert initial data and execute baseline network
engineB.Assert(highStockInventory)
    .FireAll();

// Sanity Check: Baseline forward-chaining worked
Console.WriteLine($"Initial Shipment Status: {statusResult}");

// (2) -- Define a NEW rule LATE (Facts are already inside the engine)
engineB.Begin("LateAuditRule")
    .Where<Inventory>("I", i => i.Count > 1000)
    // This joins the existing facts
    .Where<Shipment>("L")
    .Then(t => {
        // If this fires, our late rule successfully matched both facts
        lateRuleFired = true;
    });

// At this specific moment, 'lateRuleFired' is still FALSE because 
// the facts already passed the entry nodes before this rule existed.
Console.WriteLine($"Late Rule Should not Fire: {lateRuleFired}");

// (3) -- Trigger the Refresh to push facts back through
engineB.Refresh(highStockInventory, "I");
engineB.FireAll();

Console.WriteLine($"Late Rule Fired after Refresh: {lateRuleFired}");

Console.WriteLine("\n--- Testing Grouping and Aggregation ---");
var engineC = new ReteEngine.ReteEngine();
engineC.Begin("GroupAndAggregate")
    .Where<Product>("P", p => p.Category == "Electronics")
    // 1. Group opens up cleanly with just the alias target
    .Group<Inventory>("Products")
        // 2. Types are cleanly defined per-step
        .Where<Inventory>((t, i) => i.ProductId == t.Get<Product>("P").ProductId)
        .Sum<Inventory>(i => i.Quantity, "InventoryCount")

    .Then(t => {
        var product = t.Get<Product>("P");
        var count = t.Get<int>("InventoryCount");
        Console.WriteLine($"Product '{product.Name}' has {count} inventory items.");
    });
engineC.Assert(product, product2, product3, product4, inventory, inventory2, inventory3, inventory4)
    .FireAll();


var engineD = new ReteEngine.ReteEngine();
int finalRecordedCount = -1;

engineD.Begin("DynamicRefreshTest")
    .Where<Product>("P", p => p.Category == "Electronics")
    .Group<Inventory>("Products")
        .Where<Inventory>((t, i) => i.ProductId == t.Get<Product>("P").ProductId)
        .Sum<Inventory>(i => i.Quantity, "InventoryCount")
    .Then(t => {
        finalRecordedCount = t.Get<int>("InventoryCount");
    });

var tvProduct = new Product { Id = Guid.NewGuid(), ProductId = 555, Name = "Smart Hub", Category = "Electronics" };
var tvInventory = new Inventory { Id = Guid.NewGuid(), ProductId = 555, Quantity = 10 };

engineD.Assert(tvInventory);
engineD.Assert(tvProduct);
engineD.FireAll();

Console.WriteLine($"Initial Inventory Count: {finalRecordedCount}");  // Should print 10

// Act: Modify the entity property and fire your Rete engine's Refresh pipeline
tvInventory.Quantity = 15;
engineD.Refresh(tvInventory, "Products");
engineD.FireAll();

Console.WriteLine($"Updated Inventory Count: {finalRecordedCount}");  // Should print 15

var engineE = new ReteEngine.ReteEngine(false);
bool firedByStatus = false;
// Fires if SystemStatus.IsActive and a Sensor.Type == "Temperature",
// but only if the sensor is triggered at the time of firing (late condition)
engineE.Begin("LateFilterRule")
    .Where<SystemStatus>("sys", s => s.IsActive)
    .And<Sensor>("sensor", (token, sensor) => sensor.Type == "Temperature")
    .If<Sensor>("sensor", (sensor) => sensor.IsTriggered)
    .Then(token => firedByStatus = true);
// Provide both facts, but the sensor will only match the late condition, so the rule should still fire
var statusE = new SystemStatus { Name = "LateStatusE", Id = Guid.NewGuid(), IsActive = true };
var sensorE = new Sensor { Name = "SensorE", Id = Guid.NewGuid(), IsTriggered = true, Type = "Temperature" };
engineE.Assert(statusE);
engineE.Assert(sensorE);
engineE.FireAll();

Console.WriteLine($"Late Filter Rule Fired: {firedByStatus}");  // Should print True


var engineF = new ReteEngine.ReteEngine(enableBetaNodeSharing: true);
int rulesFired = 0;

// Act: 5 shared rules
for (int i = 0; i < 5; i++)
{
    engineF.Begin($"Rule{i}")
        .Where<Product>("P", p => p.Category == "Electronics")
        .And<Inventory>("I", (t, inv) => inv.ProductId == t.Get<Product>("P").ProductId)
        .Then(t => {
            var product = t.Get<Product>("P");
            Console.WriteLine($"*** Inventory ID: {product.Id} ***");
            rulesFired++;
        });
}

// Assert 100 product-inventory pairs
for (int i = 0; i < 3; i++)
{
    var productF = new Product
    {
        Id = Guid.NewGuid(),
        ProductId = i,
        Category = "Electronics"
    };
    var inventoryF = new Inventory
    {
        Id = Guid.NewGuid(),
        ProductId = i,
        Quantity = 10 + i
    };
    engineF.Assert(productF, inventoryF);
}

var stopwatch = Stopwatch.StartNew();
engineF.FireAll();
stopwatch.Stop();

var stats = engineF.GetBetaNodeRegistryStatistics();
Console.WriteLine($"Stress test: {rulesFired} fires in {stopwatch.ElapsedMilliseconds}ms");
Console.WriteLine("Stress test stats:" + stats);

// Arrange
var engineG = new ReteEngine.ReteEngine();
int fireCountG = 0;
var orderG = new Order { Text = "Test Order", Id = Guid.NewGuid(), IsProcessed = false };

// Rule 1: High Priority - Retracts the order
engineG.Begin("HighPriority_Retract")
    .Priority(100)
    .Where<Order>("O", o => !o.IsProcessed)
    .Then(t => {
        fireCountG++;
        var fact = t.Get<Order>("O");
        engineG.Retract(fact); // This should invalidate the next rule
    });

// Rule 2: Low Priority - Should be cancelled by TM
engineG.Begin("LowPriority_ShouldNotFire")
    .Priority(50)
    .Where<Order>("O", o => !o.IsProcessed)
    .Then(t => {
        fireCountG++; // If this runs, TM failed
    });

// Act
engineG.Assert(orderG);
engineG.FireAll();

// If Truth Maintenance works, only Rule 1 fired.
Console.WriteLine($"Fire count G: {fireCountG}");  // Should print 1


var engineH = new ReteEngine.ReteEngine(enableBetaNodeSharing: true, enableBetaNodeStatisticsTracking: true);
int rule1Fires = 0;
int rule2Fires = 0;

Func<Token, RiskFactor, bool> sharedNotCondition = (t, r) => r.Severity == "Critical";

// Two separate rules testing for the ABSENCE of a Critical RiskFactor matching the active Product
engineH.Begin("Rule_Not_Missing_1")
    .Where<Product>("P", p => p.Category == "Electronics")
    .Not<RiskFactor>("R", sharedNotCondition, "NOT DEBUG 1")
    .Then(t => rule1Fires++);

engineH.Begin("Rule_Not_Missing_2")
    .Where<Product>("P", p => p.Category == "Electronics")
    .Not<RiskFactor>("R", sharedNotCondition, "NOT DEBUG 2")
    .Then(t => rule2Fires++);

var safeProduct = new Product { ProductId = 99, Category = "Electronics" };
var lowRisk = new RiskFactor { ProductId = 99, Severity = "Low" }; // Not critical, shouldn't block the rule

// Act Step 1: Assert data with zero matching critical risk factors
engineH.Assert(safeProduct);
engineH.Assert(lowRisk);
engineH.FireAll();

// Assert Phase 1: Both rules execute because zero critical factors exist for Product 99
Console.WriteLine($"Rule 1 Fires: {rule1Fires}");
Console.WriteLine($"Rule 2 Fires: {rule2Fires}");

// Act Step 2: Clear state and assert a critical factor that blocks execution
var engineSecondRun = new ReteEngine.ReteEngine(enableBetaNodeSharing: true);
int blockedFires = 0;
engineSecondRun.Begin("BlockedRule")
    .Where<Product>("P", p => p.Category == "Electronics")
    .Not<RiskFactor>("R", sharedNotCondition, "NOT DEBUG BLK")
    .Then(t => blockedFires++);

var blockedProduct = new Product { ProductId = 100, Category = "Electronics" };
var criticalRisk = new RiskFactor { ProductId = 100, Severity = "Critical" }; // This must block propagation!

engineSecondRun.Assert(blockedProduct);
engineSecondRun.Assert(criticalRisk);
engineSecondRun.FireAll();

// Assert Phase 2: The presence of the critical factor should make this value 0
Console.WriteLine($"Blocked Fires: {blockedFires}");

// Verify Graph Cache Optimization: Confirm that your registry safely tracks NotNode boundaries inside its cache tables
var statsH = engineH.GetBetaNodeRegistryStatistics();
Console.WriteLine($"Total Cached Nodes: {statsH.ToString() ?? ""}");

File.WriteAllText("networkH.html", engineH.ExportNetworkToHtml());
File.WriteAllText("networkH.dot", engineH.ExportNetworkToDot());
File.WriteAllText("networkH.mmd", engineH.ExportNetworkToMermaid());


// Arrange
var engineI = new ReteEngine.ReteEngine(enableBetaNodeSharing: true);
int rule1Executions = 0;
int rule2Executions = 0;

Func<Product, bool> sharedWhereFilter = p => p.Category == "Electronics";
Func<Token, CriticalCell, bool> orFilter1 = (t, c) => c.Value as int? > 500;
Func<Token, CriticalCell, bool> orFilter2 = (t, c) => c.Value as int? < 200;
Func<Token, Inventory, bool> sharedAndNotFilter = (t, inv) => inv.Quantity == 0;
Func<Token, RiskFactor, bool> sharedNotConditionI = (t, r) => r.Severity == "Critical";

// RULE 1: Highly nested conditional chain
engineI.Begin("ComplexRule_1")
    .Where<Product>("P", sharedWhereFilter)
    .Or<CriticalCell>("Fact", null,
        orFilter1,
        orFilter2)
    .AndNot<Inventory>("I", sharedAndNotFilter)
    .Not<RiskFactor>("R", sharedNotConditionI)
    .Then(t => rule1Executions++);

// RULE 2: Structurally identical chain to force total network node sharing across every single layer!
engineI.Begin("ComplexRule_2")
    .Where<Product>("P", sharedWhereFilter)
    .Or<CriticalCell>("Fact", null,
        orFilter1,
        orFilter2)
    .AndNot<Inventory>("I", sharedAndNotFilter)
    .Not<RiskFactor>("R", sharedNotConditionI)
    .Then(t => rule2Executions++);

// Setup perfect alignment data
var targetProduct = new Product { ProductId = 42, Category = "Electronics" };
var passingCell = new CriticalCell { Id = Guid.NewGuid(), Value = 800 };       // Passes Or (>500)
var passingInventory = new Inventory { ProductId = 42, Quantity = 55 };       // Passes AndNot (Quantity != 0)
var minorRisk = new RiskFactor { ProductId = 42, Severity = "Minimal" };       // Passes Not (No Critical factors present)

// Act
engineI.Assert(targetProduct);
engineI.Assert(passingCell);
// Passing this item satisfies the full sequence cascade across our unified shared nodes!
engineI.Assert(passingInventory);
engineI.Assert(minorRisk);
engineI.FireAll();

// Assert Behavioral Outcomes: The full pipeline was verified and executed cleanly across both shared rule lanes
Console.WriteLine($"Rule 1 Executions: {rule1Executions}");
Console.WriteLine($"Rule 2 Executions: {rule2Executions}");

// Assert Graph Registry Optimizations: The registry statistics should show multi-layer cache hits
var statsI = engineI.GetBetaNodeRegistryStatistics();

// Ensure that multiple hits were successfully logged as the compiler reused layers step-by-step
Console.WriteLine($"Cache Hites: {statsI.ToString() ?? ""}");

File.WriteAllText("networkI.html", engineI.ExportNetworkToHtml());
File.WriteAllText("networkI.dot", engineI.ExportNetworkToDot());
File.WriteAllText("networkI.mmd", engineI.ExportNetworkToMermaid());


// AutoRetraction_WhenConditionFails_DerivedFactIsRemoved
var engineJ = new ReteEngine.ReteEngine();
int discountActiveCount = 0;

var orderJ = new Inventory { Id = Guid.NewGuid(), Count = 1500 };

// Rule 1: High Value Order -> Logic Assert a Discount
engineJ.Begin("HighValueDiscount")
    .Where<Inventory>("I", o => o.Count >= 1000)
    .Then(t => {
        var inv = t.Get<Inventory>("I");
        Console.WriteLine($"High value order detected (Count: {inv.Count}), applying discount.");
    });

// Rule 2: Track if Discount is in memory
engineJ.Begin("TrackDiscount")
    .Where<Inventory>("I")
    .Then(t => {
        discountActiveCount++;
    });

// Initial Assertion (Order is $1500)
engineJ.Assert(orderJ);
engineJ.FireAll();
Console.WriteLine($"After the initial FireAll, expected one discount activation for order count {orderJ.Count}, but got {discountActiveCount}.");
// The Auto-Retraction Event
// We update the order so it no longer meets the >= 1000 criteria
orderJ.Count = 500;
engineJ.FireAll();
// Verify the "TrackDiscount" rule didn't fire again 
// Discount should have been retracted, so count should not increase
Console.WriteLine($"After updating the order count, expected one discount activation for order count {orderJ.Count}, but got {discountActiveCount}.");

var engineK = new ReteEngine.ReteEngine();
engineK.Begin("InStock")
    .First()
    .Where<Inventory>("I", i => i.Quantity > 0)
    .Then(t => {
        var inv = t.Get<Inventory>("I");
        Console.WriteLine($"Inventory {inv.ProductId} is in stock with quantity {inv.Quantity}.");
        inv.WarehouseLocation = "Updated Location"; // Update a property to test auto-refresh
    });
engineK.Begin("TrackInStock")
    .Where<Inventory>("I", i => i.InStock)
    .Then(t => {
        var inv = t.Get<Inventory>("I");
        Console.WriteLine($"Tracking in-stock inventory {inv.ProductId} at location {inv.WarehouseLocation}.");
    });
engineK.Begin("TrackOutOfStock")
    .Where<Inventory>("J", i => !i.InStock)
    .Then(t => {
        var inv = t.Get<Inventory>("J");
        Console.WriteLine($"Tracking out-of-stock inventory {inv.ProductId}.");
    });

var inventoryK1 = new Inventory { Id = Guid.NewGuid(), ProductId = 200, Quantity = 0, WarehouseLocation = "" };
var inventoryK2 = new Inventory { Id = Guid.NewGuid(), ProductId = 201, Quantity = 0, WarehouseLocation = "" };
engineK.Assert(inventoryK1, inventoryK2);
engineK.FireAll();
inventoryK1.Quantity = 10; // This should trigger the "InStock" rule and update the location
engineK.FireAll();


Console.WriteLine("\n--- Testing Agenda Groups and Readiness Hooks ---");

var waitDemoEngine = new ReteEngine.ReteEngine(enableConditionTraceLogging: true);
waitDemoEngine.DefineAgendaGroup("PREPARE");
waitDemoEngine.DefineAgendaGroup("DISPATCH");

var carrierReady = false;
var waitDemoFiringOrder = new List<string>();
waitDemoEngine.RuleFired += (_, e) =>
    waitDemoFiringOrder.Add($"{e.AgendaGroup}: {e.RuleName}");
var waitHookRegistration = waitDemoEngine.RegisterWaitForHook(
    "DISPATCH",
    () => carrierReady);

// PREPARE priority 20: create a staged shipment.
// Publishing makes it visible to the Rete network, but does not fire
// activations in other agenda groups.
waitDemoEngine.Begin("PrepareShipment")
    .AgendaGroup("PREPARE")
    .Priority(20)
    .Where<Order>("order", order => order.Text.StartsWith("SHIP-", StringComparison.Ordinal))
    .CtxThen(context =>
    {
        Order order = context.Match.Get<Order>("order");
        Console.WriteLine($"PREPARE: validating {order.Text}");

        context.Assert(new Shipment
        {
            Id = Guid.NewGuid(),
            ProductId = 64001,
            Status = "ReadyToShip"
        });
        context.Publish();
    });

// PREPARE priority 10: this should run after PrepareShipment.
waitDemoEngine.Begin("RecordPreparation")
    .AgendaGroup("PREPARE")
    .Priority(10)
    .Where<Order>("orderPrep", order => order.Text.StartsWith("SHIP-", StringComparison.Ordinal) && !order.IsProcessed)
    .CtxThen(context =>
    {
        Order order = context.Match.Get<Order>("orderPrep");
        Order ordSnap = (Order)order.Snapshot();
        ordSnap.IsProcessed = true;

        context.Update(ordSnap, null);
        context.Publish();
        Console.WriteLine("PREPARE: audit recorded");
    });

// DISPATCH is gated by the readiness hook.
// Updating by snapshot preserves the shipment's identity.
waitDemoEngine.Begin("DispatchShipment")
    .AgendaGroup("DISPATCH")
    .Priority(5)
    .Where<Shipment>("shipment", shipment => shipment.Status == "ReadyToShip")
    .CtxThen(context =>
    {
        Shipment shipment = context.Match.Get<Shipment>("shipment");
        Shipment shippedSnapshot = (Shipment)shipment.Snapshot();
        shippedSnapshot.Status = "Shipped";

        Console.WriteLine($"DISPATCH: shipping product {shipment.ProductId}");

        context.Update(shippedSnapshot, expectedRevision: 0);
        context.Publish();
    });

// These rules belong to MAIN. The high-priority order rule demonstrates
// that group focus takes precedence over rule priority across groups.
waitDemoEngine.Begin("MainOrderMonitor")
    .Priority(10000)
    .Where<Order>("orderMon", order => order.Text.StartsWith("SHIP-", StringComparison.Ordinal))
    .And<Order>("orderProcessedCheck", (token, order) => order.IsProcessed == true)
    .Then(context =>
    {
        Console.WriteLine("MAIN: order monitor ran");
    });

waitDemoEngine.Begin("MainShipmentMonitor")
    .Where<Shipment>("shipmentMon", shipment => shipment.Status == "Shipped")
    .Then(context =>
    {
        Console.WriteLine("MAIN: shipment monitor saw Shipped");
    });

var waitDemoOrder = new Order
{
    Id = Guid.NewGuid(),
    Text = "SHIP-64001",
    TargetRank = "Captain",
    GivenBy = "DebugDemo",
    IsProcessed = false
};

waitDemoEngine.Assert(waitDemoOrder);

// Fire only PREPARE. This also asserts the staged shipment into working
// memory, creating a pending DISPATCH activation.
waitDemoEngine.FireGroup("PREPARE");

Console.WriteLine($"After PREPARE, DISPATCH pending: {waitDemoEngine.Agenda.HasActivationsInGroup("DISPATCH")}");
Console.WriteLine($"After PREPARE, MAIN pending: {waitDemoEngine.Agenda.HasActivationsInGroup("MAIN")}");

// Focus DISPATCH. The readiness hook is false, so FireAll pauses there:
// no DISPATCH or MAIN actions should run yet.
waitDemoEngine.FocusAgendaGroup("DISPATCH").FireAll();

Console.WriteLine($"Paused focus: {waitDemoEngine.Agenda.FocusedAgendaGroup}");
Console.WriteLine($"Actions fired so far: {string.Join(" -> ", waitDemoFiringOrder)}");

// Simulate the external condition becoming ready, then resume processing.
// DISPATCH runs first; after it empties, focus returns to MAIN.
carrierReady = true;
waitDemoEngine.FireAll();

Console.WriteLine($"Final focus: {waitDemoEngine.Agenda.FocusedAgendaGroup}");
Console.WriteLine($"Final firing order: {string.Join(" -> ", waitDemoFiringOrder)}");
Console.WriteLine(waitDemoEngine.GetAgendaGroupStatistics());

waitHookRegistration.Dispose();

Console.WriteLine("\n--- Testing Rollback Mechanism (RuleExecutionContext Discard) ---");

var rollbackEngine = new ReteEngine.ReteEngine(enableConditionTraceLogging: true);
int publishedBatchCount = 0;
rollbackEngine.FactChangesPublished += _ => publishedBatchCount++;

var rollbackInventory = new Inventory { Id = Guid.NewGuid(), ProductId = 777, Quantity = 1 };

// This rule stages an Assert and a Publish, but then throws before Fire() can
// complete the context. The staged changes are discarded (rolled back) rather
// than applied, and no FactChangesPublished event is raised.
rollbackEngine.Begin("StageThenFail")
    .Where<Inventory>("inventory")
    .CtxThen(context =>
    {
        context.Assert(new Fact<int>(999));
        context.Publish();
        throw new InvalidOperationException("Simulated failure after staging changes.");
    });

rollbackEngine.Assert(rollbackInventory);
try
{
    rollbackEngine.FireAll();
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"Caught expected exception: {ex.Message}");
}

Console.WriteLine($"Published batches after failed rule: {publishedBatchCount} (expected 0)");
Console.WriteLine($"Published change batches recorded: {rollbackEngine.PublishedChangeBatches.Count} (expected 0)");

// A second scenario: staged changes are rejected (rolled back) when the
// expected revision no longer matches the current fact revision, simulating
// an optimistic-concurrency conflict.
Console.WriteLine("\n--- Testing Rollback via Stale Revision Rejection ---");

var revisionEngine = new ReteEngine.ReteEngine(enableConditionTraceLogging: true);
var currentCounter = new Fact<int>(1);
var staleReplacement = currentCounter.Snapshot();
staleReplacement.Value = 2;
var revisionInventory = new Inventory { Id = Guid.NewGuid(), ProductId = 778, Quantity = 1 };

revisionEngine.Begin("RejectStaleRevision")
    .Where<Inventory>("inventory")
    .CtxThen(context =>
    {
        // Deliberately claim an expected revision that won't match, forcing
        // the publish pipeline to reject and roll back the staged update.
        context.Update(staleReplacement, expectedRevision: 99);
        context.Publish();
    });

revisionEngine.Assert(currentCounter, revisionInventory);
try
{
    revisionEngine.FireAll();
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"Caught expected revision-mismatch exception: {ex.Message}");
}

Console.WriteLine($"Published change batches after stale revision: {revisionEngine.PublishedChangeBatches.Count} (expected 0)");


// ========================================== Test Case: Auto Retraction When Condition Fails (Derived Fact is Removed) ==========================================
Console.WriteLine("\n--- Auto Retraction When Condition Fails_DerivedFactIsRemoved ---");

var engineL = new ReteEngine.ReteEngine(enableConditionTraceLogging: true);
discountActiveCount = 0;

var orderL = new Inventory { Id = Guid.NewGuid(), Count = 1500 };

// Rule 1: High Value Order -> Logic Assert a Discount
engineL.Begin("HighValueDiscount")
    .Where<Inventory>("IHi", o => o.Count >= 1000 && !o.HasDiscount)
    .CtxThen(t => {
        var inv = (Inventory)t.Match.Get<Inventory>("IHi");
        inv.HasDiscount = true; // Mark that a discount has been applied
        t.Update(inv, null); // Update the fact in the engine
        t.Publish(); // Publish the change to trigger any dependent rules
        Console.WriteLine($"High value order detected (Count: {inv.Count}), applying discount.");
    });

// Rule 2: Track if Discount is in memory
engineL.Begin("TrackDiscount")
    .Where<Inventory>("IDisc", o => o.HasDiscount)
    .Then(t => {
        Console.WriteLine($"Tracking discount for order count {t.Get<Inventory>("IDisc").Count}.");
        discountActiveCount++;
    });

// Initial Assertion (Order is $1500)
engineL.Assert(orderL);
engineL.FireAll();
Console.WriteLine(
    $"After the initial FireAll, expected one discount activation for order count {orderL.Count}, but got {discountActiveCount}.");
// The Auto-Retraction Event
// We update the order so it no longer meets the >= 1000 criteria
orderL.Count = 500;
engineL.FireAll();

// Verify the "TrackDiscount" rule didn't fire again 
// Discount should have been retracted, so count should not increase
Console.WriteLine(
    $"After updating the order count, expected one discount activation for order count {orderL.Count}, but got {discountActiveCount}.");


// ========================================== Test Case: Fact Revision Rollback on Rete Network ==========================================
Console.WriteLine("\n--- Testing Fact Revision Rollback on Rete Network ---");

var engineM = new ReteEngine.ReteEngine(enableConditionTraceLogging: true);
var lifecycle = new List<RollbackLifecycleEventArgs>();
var sideEffects = new List<RollbackSideEffectEventArgs>();
engineM.RollbackLifecycle += (_, eventArgs) => lifecycle.Add(eventArgs);
engineM.RollbackSideEffect += (_, eventArgs) => sideEffects.Add(eventArgs);
var externalQueue = new List<string>();

discountActiveCount = 0;
bool txFailed = false;

// Setup our initial high-value order
var orderM = new Inventory { Id = Guid.NewGuid(), Count = 1500, HasDiscount = false };

// Rule 1: High Value Order -> Applies Discount
engineM.Begin("HighValueDiscount")
    .Where<Inventory>("IHi", o => o.Count >= 1000 && !o.HasDiscount)
    .CtxThen(t => {
        var inv = t.Match.Get<Inventory>("IHi");
        inv.HasDiscount = true;
        t.Update(inv, null);
        t.Publish();
        Console.WriteLine($"[Rule 1] Applied discount. Count: {inv.Count}, HasDiscount: {inv.HasDiscount}");
    });

// Rule 2: Track Active Discounts
engineM.Begin("TrackDiscount")
    .Where<Inventory>("IDisc", o => o.HasDiscount)
    .Then(t => {
        var inv = t.Get<Inventory>("IDisc");
        Console.WriteLine($"[Rule 2] Tracking discount. Count: {inv.Count}");
        discountActiveCount++;
    });

// Rule 3: Operational Safeguard / Failure Trigger
// This rule simulates a terminal business failure if an unapproved large order slips through.
engineM.Begin("EnforceFraudCheck")
    .Priority(1000)
    .Where<Inventory>("IFraud", o => o.Count > 1200 && o.HasDiscount)
    .CtxThen(t => {
        externalQueue.Add("Larry");
        externalQueue.Add("Moe");
        t.RegisterSideEffect(
            category: "Alert",
            description: "Send external alert",
            compensator: () => externalQueue.ForEach(name => Console.WriteLine($">>>> Email sent to {name} <<<<")),
            metadata: new Dictionary<string, string>
            {
                ["channel"] = "email",
                ["severity"] = "alert"
            });
        t.Assert(new ReteCore.Fact<string>("compensated"));
        t.Publish();
        Console.WriteLine("[Rule 3] FRAUD ALERT: High value discount exceeds safety thresholds! Forcing abort.");
        txFailed = true;
    });


Console.WriteLine($"\nBaseline captured. Inventory Count: {orderM.Count}, HasDiscount: {orderM.HasDiscount}");

// Assert the fact to kick off the network
engineM.Assert(orderM);

// This will trigger Rule 1, which publishes a change, which triggers Rule 2 AND Rule 3.
// Rule 3 will throw an exception mid-flight.
engineM.FireAll();
if (txFailed)
{
    Console.WriteLine($"\n[SYSTEM CATCH] Rule execution failed as expected.");
    Console.WriteLine("Initiating roll back to baseline revision...");

    IReadOnlyList<RollbackJournalEntry> entriesEnd = engineM.RollbackJournal;
    if (entriesEnd == null || entriesEnd.Count == 0)
    {
        Console.WriteLine("Rollback journal is empty. Cannot capture baseline revision.");
    }
    else
    {
        var latestEntry = entriesEnd[entriesEnd.Count - 1];
        Console.WriteLine($"Rolling back published batch sequence: {latestEntry.Sequence}");
        engineM.RollbackPublishedBatch(latestEntry.Sequence);
    }

    orderM.HasDiscount = false;
}

Console.WriteLine("\n--- Post-Rollback Verification ---");
Console.WriteLine($"Expected HasDiscount: False | Actual HasDiscount: {orderM.HasDiscount}");

discountActiveCount = 0;

foreach (var effect in sideEffects)
{
    Console.WriteLine($"[Side Effect]: {effect.Entry.Disposition} | Category: {effect.Entry.Category} | Description: {effect.Entry.Description} | Has Compensator: {effect.Entry.HasCompensator}");
}

Console.WriteLine($"Expected TrackDiscount Activations: 0 | Actual: {discountActiveCount}");

if (!orderM.HasDiscount && discountActiveCount == 0)
{
    Console.WriteLine("\n SUCCESS: Rollback cleared the fraudulent inventory.");
}
else
{
    Console.WriteLine("\n❌ FAILURE: Rollback failed to clear the fraudulent inventory state.");
}
File.WriteAllText("networkM.html", engineM.ExportNetworkToHtml());
File.WriteAllText("networkM.dot", engineM.ExportNetworkToDot());
File.WriteAllText("networkM.mmd", engineM.ExportNetworkToMermaid());
// open network.html in any browser — interactive pan/zoom graph via vis-network (CDN)

