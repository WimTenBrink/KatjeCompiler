namespace Fortran77Core.CodeGen;

internal static class FortranCGenerator
{
    public static string Generate(FortranProgram program)
    {
        var output = new StringBuilder("int main(void)\n{\n");
        EmitStatements(output, program.Statements, 1);
        output.Append("    return 0;\n}\n");
        return output.ToString();
    }

    private static void EmitStatements(StringBuilder output, IReadOnlyList<FortranStatement> statements, int depth)
    {
        foreach (FortranStatement statement in statements)
        {
            string indent = new(' ', depth * 4);
            switch (statement)
            {
                case FortranDeclaration declaration:
                    string type = declaration.Type == FortranType.Integer ? "int" : "double";
                    output.Append(indent).Append(type).Append(' ')
                        .AppendJoin(", ", declaration.Names.Select(ToCName)).AppendLine(";");
                    break;
                case FortranAssignment assignment:
                    output.Append(indent).Append(ToCName(assignment.Name)).Append(" = ")
                        .Append(Expression(assignment.Value)).AppendLine(";");
                    break;
                case FortranPrint print:
                    for (int index = 0; index < print.Values.Count; index++)
                    {
                        if (index > 0) output.Append(indent).AppendLine("rb_console_write_text(\" \");");
                        output.Append(indent).Append("rb_console_write_number((double)(")
                            .Append(Expression(print.Values[index])).AppendLine("));");
                    }
                    output.Append(indent).AppendLine("rb_console_newline();");
                    break;
                case FortranIf conditional:
                    output.Append(indent).Append("if (").Append(Expression(conditional.Condition)).AppendLine(") {");
                    EmitStatements(output, conditional.Body, depth + 1);
                    output.Append(indent).AppendLine("}");
                    break;
            }
        }
    }

    private static string Expression(FortranExpression expression) => expression switch
    {
        FortranNumber number => number.Value.Replace('D', 'e').Replace('d', 'e'),
        FortranVariable variable => ToCName(variable.Name),
        FortranUnary unary => $"({unary.Operator}{Expression(unary.Operand)})",
        FortranBinary binary => $"({Expression(binary.Left)} {COperator(binary.Operator)} {Expression(binary.Right)})",
        _ => throw new InvalidOperationException("Unknown Fortran expression node.")
    };

    private static string COperator(string op) => op switch { "=" => "==", "/=" => "!=", _ => op };
    private static string ToCName(string name) => "f77_" + name.ToLowerInvariant();
}
