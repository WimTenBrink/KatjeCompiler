namespace Algol60Core.CodeGen;

internal static class AlgolCGenerator
{
    public static string Generate(AlgolProgram program)
    {
        var output = new StringBuilder("int main(void)\n{\n");
        foreach (AlgolDeclaration declaration in program.Declarations)
        {
            output.Append("    ").Append(declaration.Type == AlgolType.Integer ? "int" : "double").Append(' ')
                .AppendJoin(", ", declaration.Names.Select(ToCName)).AppendLine(";");
        }
        EmitStatements(output, program.Statements, 1);
        output.Append("    return 0;\n}\n");
        return output.ToString();
    }

    private static void EmitStatements(StringBuilder output, IReadOnlyList<AlgolStatement> statements, int depth)
    {
        foreach (AlgolStatement statement in statements)
        {
            string indent = new(' ', depth * 4);
            switch (statement)
            {
                case AlgolAssignment assignment:
                    output.Append(indent).Append(ToCName(assignment.Name)).Append(" = ")
                        .Append(Expression(assignment.Value)).AppendLine(";");
                    break;
                case AlgolPrint print:
                    output.Append(indent).Append("rb_console_write_number((double)(")
                        .Append(Expression(print.Value)).AppendLine("));");
                    output.Append(indent).AppendLine("rb_console_newline();");
                    break;
                case AlgolIf conditional:
                    output.Append(indent).Append("if (").Append(Expression(conditional.Condition)).AppendLine(") {");
                    EmitStatements(output, [conditional.Then], depth + 1);
                    if (conditional.Else is not null)
                    {
                        output.Append(indent).AppendLine("} else {");
                        EmitStatements(output, [conditional.Else], depth + 1);
                    }
                    output.Append(indent).AppendLine("}");
                    break;
                case AlgolBlock block:
                    output.Append(indent).AppendLine("{");
                    EmitStatements(output, block.Statements, depth + 1);
                    output.Append(indent).AppendLine("}");
                    break;
            }
        }
    }

    private static string Expression(AlgolExpression expression) => expression switch
    {
        AlgolNumber number => number.Value,
        AlgolVariable variable => ToCName(variable.Name),
        AlgolUnary unary => $"({unary.Operator}{Expression(unary.Operand)})",
        AlgolBinary binary => $"({Expression(binary.Left)} {COperator(binary.Operator)} {Expression(binary.Right)})",
        _ => throw new InvalidOperationException("Unknown ALGOL expression node.")
    };

    private static string COperator(string op) => op switch { "=" => "==", "<>" or "!=" => "!=", _ => op };
    private static string ToCName(string name) => "alg_" + name.ToLowerInvariant();
}
