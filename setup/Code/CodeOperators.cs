namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// What the operators give, for the code as it runs and for a constant's value when the code is checked.  They work
/// as an installer Inno Setup made has them (checked 31 December 2026): whole numbers wrap at 32 bits, <c>div</c>
/// and <c>mod</c> round towards zero, and strings compare by their characters' numbers, so a capital is not its
/// small letter and comes before it.
/// </summary>
internal static class CodeOperators
{
    /// <param name="type">The type of what the operator gives.</param>
    /// <exception cref="DivideByZeroException"><c>div</c> or <c>mod</c> by zero.</exception>
    public static CodeValue Apply(Operator op, CodeType type, CodeValue left, CodeValue right) => op switch
    {
        Operator.Add => Number(type, left.Number + right.Number),
        Operator.Subtract => Number(type, left.Number - right.Number),
        Operator.Multiply => Number(type, left.Number * right.Number),
        Operator.Divide => right.Number == 0 ? throw new DivideByZeroException() : Number(type, left.Number / right.Number),
        Operator.Modulo => right.Number == 0 ? throw new DivideByZeroException() : Number(type, left.Number % right.Number),
        Operator.Concatenate => CodeValue.Of(left.Text + right.Text),
        Operator.And => CodeValue.Of(left.Truth && right.Truth),
        Operator.Or => CodeValue.Of(left.Truth || right.Truth),
        Operator.BitAnd => Number(type, left.Number & right.Number),
        Operator.BitOr => Number(type, left.Number | right.Number),
        Operator.Equal => CodeValue.Of(Compare(left, right) == 0),
        Operator.NotEqual => CodeValue.Of(Compare(left, right) != 0),
        Operator.Less => CodeValue.Of(Compare(left, right) < 0),
        Operator.LessOrEqual => CodeValue.Of(Compare(left, right) <= 0),
        Operator.Greater => CodeValue.Of(Compare(left, right) > 0),
        Operator.GreaterOrEqual => CodeValue.Of(Compare(left, right) >= 0),
        _ => throw new InvalidOperationException(),
    };

    /// <summary>An operator with one operand.  <see cref="Operator.Add"/> is a plus sign, which changes nothing.</summary>
    public static CodeValue Apply(Operator op, CodeType type, CodeValue operand) => op switch
    {
        Operator.Not => CodeValue.Of(!operand.Truth),
        Operator.BitNot => Number(type, ~operand.Number),
        Operator.Negate => Number(type, -operand.Number),
        Operator.Add => operand,
        _ => throw new InvalidOperationException(),
    };

    private static CodeValue Number(CodeType type, long number) => CodeValue.Of(CodeTypes.Narrow(type, number));

    private static int Compare(CodeValue left, CodeValue right) =>
        left.Text is not null ? string.CompareOrdinal(left.Text, right.Text ?? "") : left.Number.CompareTo(right.Number);
}
