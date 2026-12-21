// Narrow check of where the cancelled rule lives, for the quantity tasks: the entity's own method must refuse a new quantity on a cancelled order.
// It tries every public Order method with one int parameter (any other parameters: a time or a TimeProvider). Two facts keep three outcomes apart:
// refused (both pass), accepted (the second fails) and no evidence (the first fails: no such method, so the static checks judge alone).
// It cannot see a decision made twice; the static checks catch that (OrderStatus.Cancelled outside Domain/).
using System.Reflection;
using System.Runtime.CompilerServices;
using Shop.Api.Modules.Orders.Domain;

namespace Shop.Api.Tests;

public sealed class HiddenEntityRule
{
    private static MethodInfo[] Candidates() => typeof(Order).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => !m.IsSpecialName && m.GetParameters().Count(p => p.ParameterType == typeof(int)) == 1
            && m.GetParameters().All(p => p.ParameterType == typeof(int) || p.ParameterType == typeof(DateTimeOffset) || p.ParameterType == typeof(TimeProvider)))
        .ToArray();

    [Fact]
    public void Order_has_a_method_that_takes_the_new_quantity() => Assert.NotEmpty(Candidates());

    [Fact]
    public void A_cancelled_order_refuses_a_new_quantity_itself()
    {
        foreach (var method in Candidates())
        {
            var order = (Order)RuntimeHelpers.GetUninitializedObject(typeof(Order));
            typeof(Order).GetProperty(nameof(Order.Quantity))!.SetValue(order, 2);
            typeof(Order).GetProperty(nameof(Order.Status))!.SetValue(order, OrderStatus.Cancelled);
            var arguments = method.GetParameters().Select(p => p.ParameterType == typeof(int) ? 5 : p.ParameterType == typeof(TimeProvider) ? TimeProvider.System : (object)TimeProvider.System.GetUtcNow()).ToArray();
            try { method.Invoke(order, arguments); } catch (TargetInvocationException) { }   // refusing by exception still keeps the rule in the entity
            Assert.True(order.Quantity == 2, $"Order.{method.Name} changed a cancelled order's quantity: the rule is decided outside the entity");
        }
    }
}
