// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace DevTools.RuntimeCSharp
{
    /// <summary> A mistake in a script, with where it is </summary>
    public sealed class ScriptError : Exception
    {
        public readonly int Line, Column;
        public ScriptError(string message, int line, int column) : base(message)
        {
            Line = line;
            Column = column;
        }
        public override string ToString() => $"line {Line}, column {Column}: {Message}";
    }

    /// <summary> Thrown inside a script whose loops have run too long, so a mistake cannot freeze the game </summary>
    public sealed class ScriptTimeout : Exception
    {
        public ScriptTimeout() : base("A loop ran over a million times in one call: stopped") { }
    }

    public enum TokenKind { Name, Number, String, Symbol, End }

    public readonly struct Token
    {
        public readonly TokenKind Kind;
        public readonly string Text;
        public readonly int Line, Column;
        public Token(TokenKind kind, string text, int line, int column)
        {
            Kind = kind;
            Text = text;
            Line = line;
            Column = column;
        }
        public override string ToString() => Kind == TokenKind.End ? "end of script" : $"'{Text}'";
    }

    public static class Lexer
    {
        static readonly string[] Symbols =
        {
            "++", "--", "+=", "-=", "*=", "/=", "%=", "==", "!=", "<=", ">=", "&&", "||",
            "+", "-", "*", "/", "%", "=", "<", ">", "!", "?", ":", "(", ")", "{", "}", ",", ";", ".",
        };

        public static List<Token> Read(string source)
        {
            var tokens = new List<Token>();
            int i = 0, line = 1, lineStart = 0;
            while (true)
            {
                // Whitespace and comments
                while (i < source.Length)
                {
                    char c = source[i];
                    if (c == '\n')
                    {
                        line++;
                        lineStart = ++i;
                    }
                    else if (char.IsWhiteSpace(c)) i++;
                    else if (c == '/' && i + 1 < source.Length && source[i + 1] == '/')
                        while (i < source.Length && source[i] != '\n') i++;
                    else if (c == '/' && i + 1 < source.Length && source[i + 1] == '*')
                    {
                        int end = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                        if (end < 0) throw new ScriptError("Comment never closed", line, i - lineStart + 1);
                        for (int k = i; k < end; k++)
                            if (source[k] == '\n')
                            {
                                line++;
                                lineStart = k + 1;
                            }
                        i = end + 2;
                    }
                    else break;
                }
                int column = i - lineStart + 1;
                if (i >= source.Length)
                {
                    tokens.Add(new Token(TokenKind.End, "", line, column));
                    return tokens;
                }

                char ch = source[i];
                if (char.IsLetter(ch) || ch == '_')
                {
                    int start = i;
                    while (i < source.Length && (char.IsLetterOrDigit(source[i]) || source[i] == '_')) i++;
                    tokens.Add(new Token(TokenKind.Name, source.Substring(start, i - start), line, column));
                }
                else if (char.IsDigit(ch) || ch == '.' && i + 1 < source.Length && char.IsDigit(source[i + 1]))
                {
                    int start = i;
                    while (i < source.Length && (char.IsDigit(source[i]) || source[i] == '.')) i++;
                    if (i < source.Length && (source[i] == 'f' || source[i] == 'F')) i++;
                    tokens.Add(new Token(TokenKind.Number, source.Substring(start, i - start), line, column));
                }
                else if (ch == '"')
                {
                    var text = new StringBuilder();
                    i++;
                    while (true)
                    {
                        if (i >= source.Length || source[i] == '\n') throw new ScriptError("String never closed", line, column);
                        char s = source[i++];
                        if (s == '"') break;
                        if (s == '\\' && i < source.Length)
                        {
                            char e = source[i++];
                            text.Append(e == 'n' ? '\n' : e == 't' ? '\t' : e);
                        }
                        else text.Append(s);
                    }
                    tokens.Add(new Token(TokenKind.String, text.ToString(), line, column));
                }
                else
                {
                    string symbol = null;
                    foreach (var s in Symbols)
                        if (string.CompareOrdinal(source, i, s, 0, s.Length) == 0)
                        {
                            symbol = s;
                            break;
                        }
                    if (symbol == null) throw new ScriptError($"Unexpected character '{ch}'", line, column);
                    tokens.Add(new Token(TokenKind.Symbol, symbol, line, column));
                    i += symbol.Length;
                }
            }
        }
    }

    // ------------------------------------------------------------------ syntax tree

    public abstract class Node
    {
        public int Line, Column;
    }

    public abstract class Expr : Node { }
    public sealed class LiteralExpr : Expr { public object Value; }
    public sealed class NameExpr : Expr { public string Name; }
    public sealed class MemberExpr : Expr { public Expr Target; public string Name; }
    public sealed class CallExpr : Expr { public Expr Target; public string Name; public List<Expr> Args; }
    public sealed class NewExpr : Expr { public string Type; public List<Expr> Args; }
    public sealed class UnaryExpr : Expr { public string Op; public Expr Operand; }
    public sealed class BinaryExpr : Expr { public string Op; public Expr Left, Right; }
    public sealed class AssignExpr : Expr { public string Op; public Expr Target, Value; }
    public sealed class StepExpr : Expr { public string Op; public bool Prefix; public Expr Target; }
    public sealed class ConditionalExpr : Expr { public Expr Condition, IfTrue, IfFalse; }

    public abstract class Stmt : Node { }
    public sealed class ExprStmt : Stmt { public Expr Expr; }
    public sealed class VarStmt : Stmt { public string Type, Name; public Expr Init; }
    public sealed class BlockStmt : Stmt { public List<Stmt> Body = new List<Stmt>(); }
    public sealed class IfStmt : Stmt { public Expr Condition; public Stmt Then, Else; }
    public sealed class WhileStmt : Stmt { public Expr Condition; public Stmt Body; }
    public sealed class ForStmt : Stmt { public Stmt Init; public Expr Condition; public List<Expr> Steps = new List<Expr>(); public Stmt Body; }
    public sealed class ReturnStmt : Stmt { public Expr Value; }
    public sealed class JumpStmt : Stmt { public bool IsBreak; }

    /// <summary> Recursive descent over a C# subset: statements, expressions with C#'s precedence, members, calls, new </summary>
    public sealed class Parser
    {
        readonly List<Token> tokens;
        int at;

        Parser(List<Token> tokens) => this.tokens = tokens;

        public static BlockStmt Parse(string source)
        {
            var parser = new Parser(Lexer.Read(source));
            var block = new BlockStmt { Line = 1, Column = 1 };
            while (parser.Peek.Kind != TokenKind.End) block.Body.Add(parser.Statement());
            return block;
        }

        Token Peek => tokens[at];
        Token PeekAt(int k) => tokens[Math.Min(at + k, tokens.Count - 1)];
        Token Next() => tokens[at++];
        bool Is(string symbol) => Peek.Kind == TokenKind.Symbol && Peek.Text == symbol || Peek.Kind == TokenKind.Name && Peek.Text == symbol;

        bool Accept(string symbol)
        {
            if (!Is(symbol)) return false;
            at++;
            return true;
        }

        Token Expect(string symbol)
        {
            if (!Is(symbol)) throw Error($"Expected '{symbol}' but found {Peek}", Peek);
            return Next();
        }

        static ScriptError Error(string message, Token t) => new ScriptError(message, t.Line, t.Column);

        static T At<T>(T node, Token t) where T : Node
        {
            node.Line = t.Line;
            node.Column = t.Column;
            return node;
        }

        static readonly HashSet<string> TypeWords = new HashSet<string> { "var", "int", "float", "bool", "string", "double", "object" };

        // A declaration starts with a type word, or with Name Name (a registered type and the variable)
        bool IsDeclaration => Peek.Kind == TokenKind.Name && (TypeWords.Contains(Peek.Text) || PeekAt(1).Kind == TokenKind.Name && PeekAt(2).Kind == TokenKind.Symbol && (PeekAt(2).Text == "=" || PeekAt(2).Text == ";"));

        Stmt Statement()
        {
            var t = Peek;
            if (Accept("{"))
            {
                var block = At(new BlockStmt(), t);
                while (!Accept("}"))
                {
                    if (Peek.Kind == TokenKind.End) throw Error("Missing '}'", t);
                    block.Body.Add(Statement());
                }
                return block;
            }
            if (Accept("if"))
            {
                Expect("(");
                var s = At(new IfStmt { Condition = Expression() }, t);
                Expect(")");
                s.Then = Statement();
                if (Accept("else")) s.Else = Statement();
                return s;
            }
            if (Accept("while"))
            {
                Expect("(");
                var s = At(new WhileStmt { Condition = Expression() }, t);
                Expect(")");
                s.Body = Statement();
                return s;
            }
            if (Accept("for"))
            {
                Expect("(");
                var s = At(new ForStmt(), t);
                if (!Accept(";")) s.Init = SimpleStatement();
                if (!Is(";")) s.Condition = Expression();
                Expect(";");
                if (!Is(")"))
                    do s.Steps.Add(Expression());
                    while (Accept(","));
                Expect(")");
                s.Body = Statement();
                return s;
            }
            if (Accept("return"))
            {
                var s = At(new ReturnStmt(), t);
                if (!Is(";")) s.Value = Expression();
                Expect(";");
                return s;
            }
            if (Accept("break") || Accept("continue"))
            {
                Expect(";");
                return At(new JumpStmt { IsBreak = t.Text == "break" }, t);
            }
            return SimpleStatement();
        }

        // A declaration or an expression, ended by ';'
        Stmt SimpleStatement()
        {
            var t = Peek;
            Stmt s;
            if (IsDeclaration)
            {
                string type = Next().Text;
                var name = Next();
                if (name.Kind != TokenKind.Name) throw Error($"Expected a variable name but found {name}", name);
                var v = At(new VarStmt { Type = type, Name = name.Text }, t);
                if (Accept("=")) v.Init = Expression();
                else if (type == "var") throw Error("'var' needs a value to take its type from", t);
                s = v;
            }
            else s = At(new ExprStmt { Expr = Expression() }, t);
            if (!Accept(";"))
            {
                // A bare expression at the very end may skip its ';' (handy in the console)
                if (Peek.Kind != TokenKind.End || s is VarStmt) throw Error($"Expected ';' but found {Peek}", Peek);
            }
            return s;
        }

        public Expr Expression() => Assignment();

        Expr Assignment()
        {
            var left = Conditional();
            var t = Peek;
            if (t.Kind == TokenKind.Symbol && (t.Text == "=" || t.Text == "+=" || t.Text == "-=" || t.Text == "*=" || t.Text == "/=" || t.Text == "%="))
            {
                Next();
                if (!(left is NameExpr || left is MemberExpr)) throw Error("Only variables and members can be assigned to", t);
                return At(new AssignExpr { Op = t.Text, Target = left, Value = Assignment() }, t);
            }
            return left;
        }

        Expr Conditional()
        {
            var c = Binary(0);
            var t = Peek;
            if (!Accept("?")) return c;
            var a = Expression();
            Expect(":");
            return At(new ConditionalExpr { Condition = c, IfTrue = a, IfFalse = Conditional() }, t);
        }

        static readonly string[][] Levels =
        {
            new[] { "||" }, new[] { "&&" }, new[] { "==", "!=" }, new[] { "<", ">", "<=", ">=" }, new[] { "+", "-" }, new[] { "*", "/", "%" },
        };

        Expr Binary(int level)
        {
            if (level == Levels.Length) return Unary();
            var left = Binary(level + 1);
            while (Peek.Kind == TokenKind.Symbol && Array.IndexOf(Levels[level], Peek.Text) >= 0)
            {
                var t = Next();
                left = At(new BinaryExpr { Op = t.Text, Left = left, Right = Binary(level + 1) }, t);
            }
            return left;
        }

        Expr Unary()
        {
            var t = Peek;
            if (Accept("-") || Accept("!") || Accept("+")) return At(new UnaryExpr { Op = t.Text, Operand = Unary() }, t);
            if (Accept("++") || Accept("--")) return At(new StepExpr { Op = t.Text, Prefix = true, Target = Unary() }, t);
            return Postfix();
        }

        Expr Postfix()
        {
            var e = Primary();
            while (true)
            {
                var t = Peek;
                if (Accept("."))
                {
                    var name = Next();
                    if (name.Kind != TokenKind.Name) throw Error($"Expected a member name after '.' but found {name}", name);
                    if (Accept("(")) e = At(new CallExpr { Target = e, Name = name.Text, Args = Arguments() }, name);
                    else e = At(new MemberExpr { Target = e, Name = name.Text }, name);
                }
                else if (Accept("++") || Accept("--")) e = At(new StepExpr { Op = t.Text, Prefix = false, Target = e }, t);
                else return e;
            }
        }

        List<Expr> Arguments()
        {
            var args = new List<Expr>();
            if (Accept(")")) return args;
            do args.Add(Expression());
            while (Accept(","));
            Expect(")");
            return args;
        }

        Expr Primary()
        {
            var t = Next();
            switch (t.Kind)
            {
                case TokenKind.Number:
                    string text = t.Text.TrimEnd('f', 'F');
                    bool isFloat = text.Contains(".") || t.Text.EndsWith("f") || t.Text.EndsWith("F");
                    if (isFloat)
                    {
                        if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f)) throw Error($"Bad number {t.Text}", t);
                        return At(new LiteralExpr { Value = f }, t);
                    }
                    if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) throw Error($"Number too big: {t.Text}", t);
                    return At(new LiteralExpr { Value = n }, t);
                case TokenKind.String:
                    return At(new LiteralExpr { Value = t.Text }, t);
                case TokenKind.Name:
                    if (t.Text == "true" || t.Text == "false") return At(new LiteralExpr { Value = t.Text == "true" }, t);
                    if (t.Text == "null") return At(new LiteralExpr { Value = null }, t);
                    if (t.Text == "new")
                    {
                        var type = Next();
                        if (type.Kind != TokenKind.Name) throw Error($"Expected a type after 'new' but found {type}", type);
                        Expect("(");
                        return At(new NewExpr { Type = type.Text, Args = Arguments() }, t);
                    }
                    if (Accept("(")) return At(new CallExpr { Name = t.Text, Args = Arguments() }, t);
                    return At(new NameExpr { Name = t.Text }, t);
                case TokenKind.Symbol when t.Text == "(":
                    var inner = Expression();
                    Expect(")");
                    return inner;
                default:
                    throw Error($"Expected a value but found {t}", t);
            }
        }
    }
}
