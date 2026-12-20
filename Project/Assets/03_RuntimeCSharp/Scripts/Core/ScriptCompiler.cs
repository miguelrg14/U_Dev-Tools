// Miguel Rodríguez Gallego
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

namespace DevTools.RuntimeCSharp
{
    /// <summary>
    ///     Turns a parsed script into a System.Linq.Expressions tree, type-checked as it goes, and compiles that into
    ///     a delegate: the script then runs as IL the JIT compiles like any other method. Names resolve to locals,
    ///     then parameters, then members of the first parameter (an implicit <c>this</c>), then known types
    /// </summary>
    public sealed class ScriptCompiler
    {
        public const int LoopBudget = 1_000_000;

        /// <summary> Types a script may name. More can be added with <see cref="Allow"/> </summary>
        readonly Dictionary<string, Type> types = new Dictionary<string, Type>
        {
            ["int"] = typeof(int), ["float"] = typeof(float), ["bool"] = typeof(bool), ["string"] = typeof(string),
            ["double"] = typeof(double), ["object"] = typeof(object),
            ["Vector2"] = typeof(Vector2), ["Vector3"] = typeof(Vector3), ["Color"] = typeof(Color),
            ["Mathf"] = typeof(Mathf), ["Random"] = typeof(UnityEngine.Random),
        };

        public ScriptCompiler Allow(Type type)
        {
            types[type.Name] = type;
            return this;
        }

        // Per compilation
        readonly List<Dictionary<string, ParameterExpression>> scopes = new List<Dictionary<string, ParameterExpression>>();
        readonly List<(LabelTarget breakLabel, LabelTarget continueLabel)> loops = new List<(LabelTarget, LabelTarget)>();
        ParameterExpression[] parameters;
        ParameterExpression budget;
        LabelTarget returnLabel;
        Type returnType;

        /// <summary>
        ///     Compiles <paramref name="source"/> into a lambda with the given parameters. With a return type of
        ///     <c>object</c>, a final bare expression becomes the result, as in a console
        /// </summary>
        public LambdaExpression Compile(string source, Type resultType, params (string name, Type type)[] arguments)
        {
            var tree = Parser.Parse(source);
            scopes.Clear();
            loops.Clear();
            returnType = resultType;
            parameters = arguments.Select(a => Expression.Parameter(a.type, a.name)).ToArray();
            budget = Expression.Variable(typeof(int), "loopBudget");
            returnLabel = Expression.Label(resultType, "return");

            if (resultType == typeof(object) && tree.Body.Count > 0 && tree.Body[^1] is ExprStmt last)
                tree.Body[^1] = new ReturnStmt { Value = last.Expr, Line = last.Line, Column = last.Column };

            var body = new List<Expression> { Expression.Assign(budget, Expression.Constant(LoopBudget)) };
            body.Add(Statement(tree));
            body.Add(Expression.Label(returnLabel, Default(resultType)));
            var block = Expression.Block(resultType, new[] { budget }, body);
            return Expression.Lambda(block, parameters);
        }

        public T Compile<T>(string source, params (string name, Type type)[] arguments) where T : Delegate
        {
            var invoke = typeof(T).GetMethod("Invoke");
            return (T)Compile(source, invoke.ReturnType, arguments).Compile();
        }

        static Expression Default(Type t) => t == typeof(void) ? Expression.Empty() : (Expression)Expression.Default(t);

        static string A(Type t)
        {
            string n = Name(t);
            return ("aeiou".IndexOf(char.ToLowerInvariant(n[0])) >= 0 ? "an " : "a ") + n;
        }

        static ScriptError Error(Node node, string message) => new ScriptError(message, node.Line, node.Column);

        static string Name(Type t) =>
            t == typeof(int) ? "int" : t == typeof(float) ? "float" : t == typeof(bool) ? "bool" : t == typeof(string) ? "string" :
            t == typeof(double) ? "double" : t == typeof(object) ? "object" : t == typeof(void) ? "nothing" : t.Name;

        // ------------------------------------------------------------------ statements

        Expression Statement(Stmt stmt)
        {
            switch (stmt)
            {
                case BlockStmt block:
                {
                    scopes.Add(new Dictionary<string, ParameterExpression>());
                    var list = block.Body.Select(Statement).ToList();
                    var scope = scopes[^1];
                    scopes.RemoveAt(scopes.Count - 1);
                    if (list.Count == 0) list.Add(Expression.Empty());
                    return Expression.Block(typeof(void), scope.Values, list);
                }
                case ExprStmt s:
                {
                    var e = Value(s.Expr);
                    return e;
                }
                case VarStmt v:
                {
                    var scope = scopes[^1];
                    if (Lookup(v.Name) != null || parameters.Any(p => p.Name == v.Name)) throw Error(v, $"'{v.Name}' is already defined");
                    Expression init = v.Init != null ? Value(v.Init) : null;
                    Type type;
                    if (v.Type == "var")
                    {
                        if (init.Type == typeof(void)) throw Error(v, "That gives no value to store");
                        type = init.Type;
                    }
                    else if (!types.TryGetValue(v.Type, out type)) throw Error(v, $"Unknown type '{v.Type}'");
                    var variable = Expression.Variable(type, v.Name);
                    scope[v.Name] = variable;
                    return Expression.Assign(variable, init != null ? Convert(init, type, v.Init) : Expression.Default(type));
                }
                case IfStmt s:
                {
                    var condition = Convert(Value(s.Condition), typeof(bool), s.Condition);
                    var then = Scoped(s.Then);
                    return s.Else != null ? Expression.IfThenElse(condition, then, Scoped(s.Else)) : Expression.IfThen(condition, then);
                }
                case WhileStmt s:
                    return Loop(null, s.Condition, new List<Expr>(), s.Body);
                case ForStmt s:
                {
                    scopes.Add(new Dictionary<string, ParameterExpression>());
                    var init = s.Init != null ? Statement(s.Init) : Expression.Empty();
                    var loop = Loop(init, s.Condition, s.Steps, s.Body);
                    var scope = scopes[^1];
                    scopes.RemoveAt(scopes.Count - 1);
                    return Expression.Block(typeof(void), scope.Values, loop);
                }
                case ReturnStmt r:
                {
                    if (r.Value == null)
                    {
                        if (returnType != typeof(void)) throw Error(r, $"This script must return {A(returnType)}");
                        return Expression.Return(returnLabel);
                    }
                    if (returnType == typeof(void)) throw Error(r, "This script returns nothing");
                    var value = Value(r.Value);
                    if (returnType == typeof(object) && value.Type == typeof(void)) return Expression.Block(value, Expression.Return(returnLabel, Expression.Constant(null)));
                    return Expression.Return(returnLabel, Convert(value, returnType, r.Value));
                }
                case JumpStmt j:
                {
                    if (loops.Count == 0) throw Error(j, $"'{(j.IsBreak ? "break" : "continue")}' outside a loop");
                    return j.IsBreak ? Expression.Break(loops[^1].breakLabel) : Expression.Continue(loops[^1].continueLabel);
                }
            }
            throw Error(stmt, "Unknown statement");
        }

        // A statement in its own scope, so `if (x) var y = 1;` does not leak y
        Expression Scoped(Stmt stmt) => Statement(stmt is BlockStmt ? stmt : new BlockStmt { Body = { stmt }, Line = stmt.Line, Column = stmt.Column });

        Expression Loop(Expression init, Expr conditionExpr, List<Expr> steps, Stmt bodyStmt)
        {
            var breakLabel = Expression.Label("break");
            var continueLabel = Expression.Label("continue");
            Expression condition = conditionExpr != null ? Convert(Value(conditionExpr), typeof(bool), conditionExpr) : Expression.Constant(true);
            loops.Add((breakLabel, continueLabel));
            var body = Scoped(bodyStmt);
            loops.RemoveAt(loops.Count - 1);

            // Every turn spends one from the budget, so an endless loop throws instead of freezing the game
            var guard = Expression.IfThen(
                Expression.LessThan(Expression.PreDecrementAssign(budget), Expression.Constant(0)),
                Expression.Throw(Expression.New(typeof(ScriptTimeout))));
            var turn = new List<Expression>
            {
                Expression.IfThen(Expression.Not(condition), Expression.Break(breakLabel)),
                guard,
                body,
                Expression.Label(continueLabel),
            };
            turn.AddRange(steps.Select(Value));
            var loop = Expression.Loop(Expression.Block(typeof(void), turn), breakLabel);
            return init != null ? Expression.Block(typeof(void), init, loop) : loop;
        }

        ParameterExpression Lookup(string name)
        {
            for (int i = scopes.Count - 1; i >= 0; i--)
                if (scopes[i].TryGetValue(name, out var v)) return v;
            return null;
        }

        // ------------------------------------------------------------------ expressions

        /// <summary> An expression that must be a value (not a type name) </summary>
        Expression Value(Expr expr)
        {
            var (value, type) = Resolve(expr);
            if (value == null) throw Error(expr, $"'{Name(type)}' is a type, not a value");
            return value;
        }

        /// <summary> Either a value or, for names like Mathf, a type to look members up on </summary>
        (Expression value, Type type) Resolve(Expr expr)
        {
            switch (expr)
            {
                case LiteralExpr l:
                    return (l.Value == null ? Expression.Constant(null) : Expression.Constant(l.Value), null);
                case NameExpr n:
                {
                    var local = Lookup(n.Name);
                    if (local != null) return (local, null);
                    var parameter = parameters.FirstOrDefault(p => p.Name == n.Name);
                    if (parameter != null) return (parameter, null);
                    if (parameters.Length > 0)
                    {
                        var self = parameters[0];
                        var member = FindMember(self.Type, n.Name, false);
                        if (member != null) return (Expression.MakeMemberAccess(self, member), null);
                    }
                    if (types.TryGetValue(n.Name, out var t)) return (null, t);
                    throw Error(n, $"Unknown name '{n.Name}'");
                }
                case MemberExpr m:
                {
                    var (target, type) = Resolve(m.Target);
                    var on = target?.Type ?? type;
                    var member = FindMember(on, m.Name, target == null);
                    if (member == null) throw Error(m, $"{Name(on)} has no {(target == null ? "static " : "")}member '{m.Name}'");
                    return (Expression.MakeMemberAccess(target, member), null);
                }
                case CallExpr c:
                    return (Call(c), null);
                case NewExpr n:
                {
                    if (!types.TryGetValue(n.Type, out var t)) throw Error(n, $"Unknown type '{n.Type}'");
                    var args = n.Args.Select(Value).ToList();
                    if (args.Count == 0 && t.IsValueType) return (Expression.Default(t), null);
                    var ctor = Pick(t.GetConstructors(), args, out var converted);
                    if (ctor == null) throw Error(n, $"No {Name(t)} takes ({string.Join(", ", args.Select(a => Name(a.Type)))})");
                    return (Expression.New((ConstructorInfo)ctor, converted), null);
                }
                case UnaryExpr u:
                {
                    var operand = Value(u.Operand);
                    if (u.Op == "!") return (Expression.Not(Convert(operand, typeof(bool), u.Operand)), null);
                    if (u.Op == "+") return (operand, null);
                    try
                    {
                        return (Expression.Negate(operand), null);
                    }
                    catch (InvalidOperationException)
                    {
                        throw Error(u, $"Cannot negate {A(operand.Type)}");
                    }
                }
                case BinaryExpr b:
                    return (Binary(b, b.Op, Value(b.Left), Value(b.Right)), null);
                case ConditionalExpr c:
                {
                    var condition = Convert(Value(c.Condition), typeof(bool), c.Condition);
                    var a = Value(c.IfTrue);
                    var d = Value(c.IfFalse);
                    var common = Common(a.Type, d.Type) ?? throw Error(c, $"The two sides are {Name(a.Type)} and {Name(d.Type)}");
                    return (Expression.Condition(condition, Convert(a, common, c.IfTrue), Convert(d, common, c.IfFalse)), null);
                }
                case AssignExpr a:
                {
                    var target = Writable(a.Target);
                    var value = Value(a.Value);
                    if (a.Op != "=") value = Binary(a, a.Op.Substring(0, 1), target, value);
                    return (Expression.Assign(target, Convert(value, target.Type, a.Value, a.Op != "=")), null);
                }
                case StepExpr s:
                {
                    var target = Writable(s.Target);
                    if (!IsNumeric(target.Type)) throw Error(s, $"Cannot {(s.Op == "++" ? "increment" : "decrement")} {A(target.Type)}");
                    return (s.Op == "++"
                        ? s.Prefix ? Expression.PreIncrementAssign(target) : Expression.PostIncrementAssign(target)
                        : s.Prefix ? Expression.PreDecrementAssign(target) : Expression.PostDecrementAssign(target), null);
                }
            }
            throw Error(expr, "Unknown expression");
        }

        /// <summary>
        ///     Something that can be assigned to: a variable, a field or property with a setter, or a field of a
        ///     struct that is itself stored somewhere (p.Velocity.y), never a copy returned by a property
        /// </summary>
        Expression Writable(Expr expr)
        {
            var e = Value(expr);
            switch (e)
            {
                case ParameterExpression _:
                    return e;
                case MemberExpression m:
                    if (m.Member is PropertyInfo p && !p.CanWrite) throw Error(expr, $"'{p.Name}' cannot be set");
                    if (m.Member is FieldInfo f && (f.IsInitOnly || f.IsLiteral)) throw Error(expr, $"'{f.Name}' is read-only");
                    for (var parent = m.Expression; parent != null && parent.Type.IsValueType; parent = (parent as MemberExpression)?.Expression)
                    {
                        if (parent is ParameterExpression) break;
                        if (!(parent is MemberExpression pm && pm.Member is FieldInfo))
                            throw Error(expr, "That changes a copy, not the original: store it in a variable first");
                    }
                    return e;
            }
            throw Error(expr, "Only variables and members can be assigned to");
        }

        static MemberInfo FindMember(Type type, string name, bool isStatic)
        {
            var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            return (MemberInfo)type.GetField(name, flags) ?? type.GetProperty(name, flags);
        }

        Expression Call(CallExpr c)
        {
            Expression target = null;
            Type on;
            bool isStatic;
            if (c.Target == null)
            {
                // A bare call: a method on the implicit `this`
                if (parameters.Length == 0) throw Error(c, $"Unknown function '{c.Name}'");
                target = parameters[0];
                on = target.Type;
                isStatic = false;
            }
            else
            {
                var (value, type) = Resolve(c.Target);
                target = value;
                on = value?.Type ?? type;
                isStatic = value == null;
            }
            var args = c.Args.Select(Value).ToList();
            var flags = BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance);
            var candidates = on.GetMethods(flags).Where(m => m.Name == c.Name && !m.IsGenericMethodDefinition).ToArray();
            if (candidates.Length == 0) throw Error(c, $"{Name(on)} has no {(isStatic ? "static " : "")}method '{c.Name}'");
            var method = Pick(candidates, args, out var converted);
            if (method == null)
                throw Error(c, $"No {Name(on)}.{c.Name} takes ({string.Join(", ", args.Select(a => Name(a.Type)))})");
            return Expression.Call(isStatic ? null : target, (MethodInfo)method, converted);
        }

        /// <summary> The overload whose parameters the arguments convert to, preferring the fewest conversions </summary>
        MethodBase Pick(IEnumerable<MethodBase> candidates, List<Expression> args, out List<Expression> converted)
        {
            MethodBase best = null;
            int bestCost = int.MaxValue;
            converted = null;
            foreach (var m in candidates)
            {
                var ps = m.GetParameters();
                if (ps.Length != args.Count) continue;
                int cost = 0;
                bool ok = true;
                for (int i = 0; i < ps.Length && ok; i++)
                {
                    var from = args[i].Type;
                    var to = ps[i].ParameterType;
                    if (from == to) continue;
                    int step = ConversionCost(from, to);
                    if (step < 0) ok = false;
                    else cost += step;
                }
                if (!ok || cost >= bestCost) continue;
                best = m;
                bestCost = cost;
            }
            if (best != null)
            {
                var ps = best.GetParameters();
                converted = args.Select((a, i) => Convert(a, ps[i].ParameterType, null)).ToList();
            }
            return best;
        }

        // ------------------------------------------------------------------ types

        static bool IsNumeric(Type t) => t == typeof(int) || t == typeof(float) || t == typeof(double);

        static int Rank(Type t) => t == typeof(int) ? 0 : t == typeof(float) ? 1 : t == typeof(double) ? 2 : -1;

        /// <summary> Cost of an implicit conversion, or −1 if there is none </summary>
        static int ConversionCost(Type from, Type to)
        {
            if (from == to) return 0;
            if (IsNumeric(from) && IsNumeric(to)) return Rank(from) < Rank(to) ? Rank(to) - Rank(from) : -1;
            if (to == typeof(object)) return 3;
            if (!from.IsValueType && to.IsAssignableFrom(from)) return 1;
            if (from == typeof(object) && !to.IsValueType) return -1;
            return ImplicitOperator(from, to) != null ? 2 : -1;
        }

        static MethodInfo ImplicitOperator(Type from, Type to)
        {
            foreach (var t in new[] { from, to })
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (m.Name == "op_Implicit" && m.ReturnType == to && m.GetParameters()[0].ParameterType == from) return m;
            return null;
        }

        static Type Common(Type a, Type b)
        {
            if (a == b) return a;
            if (IsNumeric(a) && IsNumeric(b)) return Rank(a) > Rank(b) ? a : b;
            if (ConversionCost(a, b) >= 0) return b;
            if (ConversionCost(b, a) >= 0) return a;
            return null;
        }

        /// <summary> Implicit conversions only, unless <paramref name="allowNarrowing"/> (compound assignment, as in C#) </summary>
        Expression Convert(Expression e, Type to, Node at, bool allowNarrowing = false)
        {
            if (e.Type == to) return e;
            if (e is ConstantExpression c && c.Value == null && !to.IsValueType) return Expression.Constant(null, to);
            if (IsNumeric(e.Type) && IsNumeric(to) && (Rank(e.Type) < Rank(to) || allowNarrowing)) return Expression.Convert(e, to);
            if (to == typeof(object)) return Expression.Convert(e, typeof(object));
            if (!e.Type.IsValueType && to.IsAssignableFrom(e.Type)) return Expression.Convert(e, to);
            var op = ImplicitOperator(e.Type, to);
            if (op != null) return Expression.Convert(e, to, op);
            throw at != null ? Error(at, $"Cannot use {A(e.Type)} as {A(to)}") : new ScriptError($"Cannot use {A(e.Type)} as {A(to)}", 0, 0);
        }

        Expression Binary(Node at, string op, Expression left, Expression right)
        {
            if (op == "&&" || op == "||")
            {
                var l = Convert(left, typeof(bool), at);
                var r = Convert(right, typeof(bool), at);
                return op == "&&" ? Expression.AndAlso(l, r) : Expression.OrElse(l, r);
            }
            if (op == "+" && (left.Type == typeof(string) || right.Type == typeof(string)))
            {
                var concat = typeof(string).GetMethod("Concat", new[] { typeof(object), typeof(object) });
                return Expression.Call(concat, Expression.Convert(left, typeof(object)), Expression.Convert(right, typeof(object)));
            }
            if (IsNumeric(left.Type) && IsNumeric(right.Type))
            {
                var common = Rank(left.Type) > Rank(right.Type) ? left.Type : right.Type;
                left = Expression.Convert(left, common);
                right = Expression.Convert(right, common);
                if (left is UnaryExpression { Operand: var lo } && lo.Type == common) left = lo;
                if (right is UnaryExpression { Operand: var ro } && ro.Type == common) right = ro;
            }
            var kind = op switch
            {
                "+" => ExpressionType.Add, "-" => ExpressionType.Subtract, "*" => ExpressionType.Multiply, "/" => ExpressionType.Divide,
                "%" => ExpressionType.Modulo, "==" => ExpressionType.Equal, "!=" => ExpressionType.NotEqual, "<" => ExpressionType.LessThan,
                ">" => ExpressionType.GreaterThan, "<=" => ExpressionType.LessThanOrEqual, ">=" => ExpressionType.GreaterThanOrEqual,
                _ => throw Error(at, $"Unknown operator '{op}'"),
            };
            // Vector2 * 2 has no operator for int: try again with the int as a float
            foreach (var (l, r) in new[] { (left, right), (Widen(left), Widen(right)) })
            {
                try
                {
                    return Expression.MakeBinary(kind, l, r);
                }
                catch (InvalidOperationException) { }
                catch (ArgumentException) { }
            }
            throw Error(at, $"Operator '{op}' does not work on {Name(left.Type)} and {Name(right.Type)}");
        }

        static Expression Widen(Expression e) => e.Type == typeof(int) ? Expression.Convert(e, typeof(float)) : e;
    }
}
