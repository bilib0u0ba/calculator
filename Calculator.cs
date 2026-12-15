using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using sigma;


namespace calculator;

enum TokenType { Number, Ident, Var, Func, Op, LParen, RParen, Comma }
record Token(TokenType Type, string Text, int Arity = 0);
class Frame { public int Commas; public bool HasArg; }

/// <summary>
/// Публичный класс калькулятора для использования в других проектах без консольного вывода
/// </summary>
public class Calculator
{
    static readonly Dictionary<string, (int Prec, bool Right)> Ops = new()
    {
        ["+"] = (1, false), ["-"] = (1, false),
        ["*"] = (2, false), ["/"] = (2, false),
        ["neg"] = (3, true), ["^"] = (4, true),
        ["sqrt"] = (5, true), ["sin"] = (5, true), ["cos"] = (5, true), ["tan"] = (5, true),
        ["ln"] = (5, true), ["lg"] = (5, true),
        ["root"] = (5, true), ["hypot"] = (5, true), ["log"] = (5, true),
        ["max"] = (5, true), ["min"] = (5, true),
        ["arith"] = (5, true), ["geom"] = (5, true), ["harm"] = (5, true), ["sigma"] = (5, true)
    };
    // Регулярное выражение для разбиения выражения на токены (числа, операторы, функции, переменные)
    private const string TOKEN_PATTERN = @"(max|min|root|hypot|sqrt|sin|cos|tan|log|ln|lg|arith|geom|harm|sigma|[A-Za-z_][A-Za-z0-9_]*|\d+\.\d+|\d+|[-+*/(),^!])";
    
    // Набор бинарных операторов: +, -, *, /, ^
    private static readonly HashSet<string> OPERATORS = ["+", "-", "*", "/", "^"];
    
    // Постфиксные унарные операторы (применяются после операнда): !
    private static readonly HashSet<string> POSTFIX_OPERATORS = ["!"];
    
    // Унарные функции (принимают один аргумент): sqrt, sin, cos, tan, ln, lg
    private static readonly HashSet<string> UNARY_FUNCTIONS = ["sqrt", "sin", "cos", "tan", "ln", "lg"];
    
    // Бинарные функции (принимают два аргумента): root, hypot, log
    private static readonly HashSet<string> BINARY_FUNCTIONS = ["root", "hypot", "log"];
    
    // N-арные функции (принимают n аргументов): max, min, arith, geom, harm, sigma
    private static readonly HashSet<string> N_ARY_FUNCTIONS = ["max", "min", "arith", "geom", "harm", "sigma"]; 
    
    // Объединённый набор всех функций (исключая постфиксные операторы которые обрабатываются отдельно)
    public static readonly HashSet<string> ALL_FUNCTIONS = new(UNARY_FUNCTIONS.Concat(BINARY_FUNCTIONS).Concat(N_ARY_FUNCTIONS));

    // Встроенные математические константы (доступны без ввода пользователем)
    private static readonly IReadOnlyDictionary<string, decimal> CONSTANTS = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
    {
        ["pi"] = (decimal)Math.PI,
        ["e"] = (decimal)Math.E
    };

    /// <summary>
    /// Вычисляет математическое выражение и возвращает результат
    /// </summary>
    /// <param name="expression">Математическое выражение в виде строки (например, "2+3*4")</param>
    /// <returns>Результат вычисления</returns>
    /// <exception cref="ArgumentException">Выбрасывается при ошибке в выражении</exception>
    public static decimal Evaluate(string expression)
    {
        return Evaluate(expression, null);
    }

    /// <summary>
    /// Вычисляет математическое выражение с переменными и возвращает результат
    /// </summary>
    /// <param name="expression">Математическое выражение в виде строки (например, "a+b*4")</param>
    /// <param name="variables">Словарь значений переменных</param>
    /// <returns>Результат вычисления</returns>
    /// <exception cref="ArgumentException">Выбрасывается при ошибке в выражении</exception>
    public static decimal Evaluate(string expression, IReadOnlyDictionary<string, decimal>? variables)
    {
        if (string.IsNullOrWhiteSpace(expression))
            throw new ArgumentException("Выражение не должно быть пустым", nameof(expression));

        try
        {
            var parser = new ExpressionParser(expression, variables);
            var tokens = ExpressionParser.Tokenize(expression); // Разбиваем выражение на токены
            var rpnList = new List<Token>(parser.ToRpn(tokens)); // Преобразуем токены в обратную польскую нотацию (RPN)
            var calculator = new RPNCalculator(rpnList);
            return calculator.Calculate();
        }
        catch (Exception ex)
        {
            throw new ArgumentException($"Ошибка при обработке выражения 1: {ex.Message} (Inner: {ex.InnerException?.Message})", nameof(expression), ex);
        }
    }

    /// <summary>
    /// Вычисляет выражение и возвращает результат с дополнительной информацией о RPN представлении
    /// </summary>
    /// <param name="expression">Математическое выражение</param>
    /// <param name="rpnExpression">Выходной параметр с выражением в обратной польской нотации</param>
    /// <returns>Результат вычисления</returns>
    public static decimal EvaluateWithRPN(string expression, out string rpnExpression)
    {
        return EvaluateWithRPN(expression, out rpnExpression, null);
    }

    /// <summary>
    /// Вычисляет выражение с переменными и возвращает результат с дополнительной информацией о RPN представлении
    /// </summary>
    /// <param name="expression">Математическое выражение</param>
    /// <param name="rpnExpression">Выходной параметр с выражением в обратной польской нотации</param>
    /// <param name="variables">Словарь значений переменных</param>
    /// <returns>Результат вычисления</returns>
    public static decimal EvaluateWithRPN(string expression, out string rpnExpression, IReadOnlyDictionary<string, decimal>? variables)
    {
        if (string.IsNullOrWhiteSpace(expression))
            throw new ArgumentException("Выражение не должно быть пустым", nameof(expression));

        try
        {
            var parser = new ExpressionParser(expression, variables);
            var tokens = ExpressionParser.Tokenize(expression);
            var rpnList = new List<Token>(parser.ToRpn(tokens));
            rpnExpression = string.Join(" ", rpnList.Select(t => t.Text)); // Формируем строку RPN для вывода
            var calculator = new RPNCalculator(rpnList);
            return calculator.Calculate();
        }
        catch (Exception ex)
        {
            rpnExpression = "";
            throw new ArgumentException($"Ошибка при обработке выражения 2: {ex.Message}", nameof(expression), ex);
        }
    }

    /// Класс для парсинга и обработки математических выражений
    private class ExpressionParser(string expression, IReadOnlyDictionary<string, decimal>? variables)
    {
        private readonly string expression = expression;
        private readonly IReadOnlyDictionary<string, decimal> variableValues = variables is null
                ? new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, decimal>(variables, StringComparer.OrdinalIgnoreCase);
        // private readonly Queue<Token> tokenQueue = new Queue<Token>();
        private readonly Stack<Token> operatorStack = new Stack<Token>();

        public static List<Token> Tokenize(string expr)
        {
            var result = new List<Token>();
            int i = 0;
            while (i < expr.Length)
            {
                char c = expr[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (char.IsDigit(c) || c == '.')
                {
                    int j = i;
                    while (j < expr.Length && (char.IsDigit(expr[j]) || expr[j] == '.')) j++;
                    result.Add(new(TokenType.Number, expr[i..j])); i = j;
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    int j = i;
                    while (j < expr.Length && (char.IsLetterOrDigit(expr[j]) || expr[j] == '_')) j++;
                    result.Add(new(TokenType.Ident, expr[i..j])); i = j;
                }
                else
                {
                    result.Add(c switch
                    {
                        '(' => new Token(TokenType.LParen, "("),
                        ')' => new Token(TokenType.RParen, ")"),
                        ',' => new Token(TokenType.Comma, ","),
                        '+' or '-' or '*' or '/' or '^' => new Token(TokenType.Op, c.ToString()),
                        _ => throw new FormatException($"Неожиданный символ '{c}'")
                    });
                    i++;
                }
            }
            return result;
        }

        public List<Token> ToRpn(List<Token> tokens)
        {
        var output = new List<Token>();
        var ops = new Stack<Token>();
        var frames = new Stack<Frame>();
        Token? prev = null;

        void MarkArg() { if (frames.Count > 0) frames.Peek().HasArg = true; }

        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            switch (token.Type)
            {
                case TokenType.Number:
                    output.Add(token); MarkArg();
                    break;

                case TokenType.Ident:
                    if (i + 1 < tokens.Count && tokens[i + 1].Type == TokenType.LParen)
                        ops.Push(new Token(TokenType.Func, token.Text));      // имя функции
                    else
                        output.Add(new Token(TokenType.Var, token.Text));     // переменная/константа
                    MarkArg();                                  // отметка во внешнем кадре
                    break;

                case TokenType.Op:
                {
                    bool unary = token.Text == "-" &&
                        (prev == null || prev.Type is TokenType.Op or TokenType.LParen or TokenType.Comma);
                    string name = unary ? "neg" : token.Text;
                    int p = Ops[name].Item1;
                    bool right = Ops[name].Item2;
                    if (!unary)
                        while (ops.Count > 0 && ops.Peek().Type == TokenType.Op)
                        {
                            var (p2, _) = Ops[ops.Peek().Text];
                            if (p2 > p || (p2 == p && !right)) output.Add(ops.Pop());
                            else break;
                        }
                    ops.Push(new Token(TokenType.Op, name));
                    MarkArg();
                    break;
                }

                case TokenType.LParen:
                    ops.Push(token);
                    if (prev?.Type == TokenType.Ident) frames.Push(new Frame()); // скобка вызова функции
                    else MarkArg();                                    // обычная скобка
                    break;

                case TokenType.Comma:
                {
                    while (ops.Count > 0 && ops.Peek().Type != TokenType.LParen) output.Add(ops.Pop());
                    if (ops.Count == 0 || frames.Count == 0)
                        throw new FormatException("Запятая вне вызова функции");
                    var f = frames.Peek();
                    if (!f.HasArg) throw new FormatException("Пустой аргумент");
                    f.Commas++;
                    f.HasArg = false;
                    break;
                }

                case TokenType.RParen:
                {
                    while (ops.Count > 0 && ops.Peek().Type != TokenType.LParen) output.Add(ops.Pop());
                    if (ops.Count == 0) throw new FormatException("Лишняя ')'");
                    ops.Pop(); // '('
                    if (ops.Count > 0 && ops.Peek().Type == TokenType.Func)
                    {
                        var fn = ops.Pop();
                        var f = frames.Pop();
                        int arity;
                        if (f.HasArg) arity = f.Commas + 1;
                        else if (f.Commas == 0) arity = 0;       // f()
                        else throw new FormatException("Пустой аргумент после запятой");
                        output.Add(fn with { Arity = arity });
                    }
                    break;
                }
            }
            prev = token;
        }

        while (ops.Count > 0)
        {
            var o = ops.Pop();
            if (o.Type == TokenType.LParen) throw new FormatException("Незакрытая '('");
            output.Add(o);
        }
        return output;
    }

        private static bool IsNumber(string token)
        {
            // Проверяем, является ли токен числом (целым или дробным)
            return decimal.TryParse(token, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value);
        }

        private static bool IsOperator(Token token)
        {
            // Проверяем, является ли токен бинарным оператором
            return OPERATORS.Contains(token.Text);
        }

        private static bool IsPostfixOperator(Token token)
        {
            // Проверяем, является ли токен постфиксным оператором (например, !)
            return POSTFIX_OPERATORS.Contains(token.Text);
        }

        private static bool IsFunctionName(Token token)
        {
            // Проверяем, является ли токен названием функции (унарной или бинарной), исключая постфиксные операторы
            return ALL_FUNCTIONS.Contains(token.Text) && !POSTFIX_OPERATORS.Contains(token.Text);
        }

        private static bool IsVariableName(Token token)
        {
            // Переменная: идентификатор, который не является именем функции
            return Regex.IsMatch(token.Text, @"^[A-Za-z_][A-Za-z0-9_]*$") && !IsFunctionName(token);
        }
    }

    /// Класс вычисления результата выражения в обратной польской нотации (RPN)
    /// Обратная польская нотация позволяет вычислять выражение без скобок:
    /// вместо "2+3" используется "2 3 +", вместо "(2+3)*4" - "2 3 + 4 *"
    private class RPNCalculator
    {
        private readonly List<Token> rpnList;

        // Конструктор инициализирует калькулятор с списком токенов в RPN
        public RPNCalculator(List<Token> rpnList)
        {
            this.rpnList = rpnList;
        }

        public decimal Calculate()
        {
            // Стек для хранения промежуточных результатов вычислений
            var stack = new Stack<decimal>();

            // Обработаем каждый токен из выражения в обратной польской нотации
            for (int i = 0; i < rpnList.Count; i++)
            {
                Token token = rpnList[i];

                // Если токен - это число, добавляем его на стек
                if (decimal.TryParse(token.Text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number))
                {
                    stack.Push(number);
                }
                // Если токен - постфиксный оператор (например, факториал), берём один аргумент со стека и применяем оператор
                else if (POSTFIX_OPERATORS.Contains(token.Text))
                {
                    decimal a = stack.Pop();
                    decimal result = token.Text switch
                    {
                        // Факториал: n! = n × (n-1) × ... × 2 × 1
                        "!" => Factorial((int)a),
                        _ => throw new InvalidOperationException($"Неизвестный постфиксный оператор: {token}")
                    };
                    stack.Push(result);
                }
                // Если токен - унарная функция, берём один аргумент со стека и применяем функцию
                else if (UNARY_FUNCTIONS.Contains(token.Text))
                {
                    decimal a = stack.Pop();
                    decimal result = token.Text switch
                    {
                        // Квадратный корень: sqrt(a) = a^0.5
                        "sqrt" => (decimal)Math.Sqrt((double)a >= 0 ? (double)a : throw new InvalidOperationException("Невозможно вычислить квадратный корень из отрицательного числа")),
                        // Синус (угол в радианах)
                        "sin" => (decimal)Math.Sin((double)a),
                        // Косинус (угол в радианах)
                        "cos" => (decimal)Math.Cos((double)a),
                        // Тангенс (угол в радианах)
                        "tan" => (decimal)Math.Tan((double)a),
                        // Натуральный логарифм: ln(a) = log_e(a)
                        "ln" => a > 0 ? (decimal)Math.Log((double)a) : throw new InvalidOperationException("Невозможно вычислить натуральный логарифм от неположительного числа"),
                        // Десятичный логарифм: lg(a) = log_10(a)
                        "lg" => a > 0 ? (decimal)Math.Log10((double)a) : throw new InvalidOperationException("Невозможно вычислить десятичный логарифм от неположительного числа"),
                        _ => throw new InvalidOperationException($"Неизвестная функция: {token}")
                    };
                    stack.Push(result);
                }
                // Если токен - бинарная функция, берём два аргумента со стека и применяем функцию
                else if (BINARY_FUNCTIONS.Contains(token.Text))
                {
                    decimal b = stack.Pop();
                    decimal a = stack.Pop();
                    decimal result = token.Text switch
                    {  
                        // Корень степени a из b: a-th root of b = b^(1/a)
                        "root" => b > 0 ? (decimal)Math.Pow((double)b, 1.0 / (double)a) : throw new InvalidOperationException("Невозможно вычислить корень из отрицательного числа"),
                        // Гипотенуза: hypot(a,b) = sqrt(a² + b²) для прямоугольного треугольника
                        "hypot" => (decimal)Math.Sqrt((double)(a * a + b * b)),
                        // Логарифм по основанию a: log_a(b) = ln(b) / ln(a)
                        "log" => a > 0 && b > 0 && a != 1 ? (decimal)Math.Log((double)b, (double)a) : throw new InvalidOperationException("Невозможно вычислить логарифм с неправильными параметрами"),
                        _ => throw new InvalidOperationException($"Неизвестная функция: {token}")
                    };
                    stack.Push(result);
                }
                // Если токен - n-арная функция, берём n аргументов со стека и применяем функцию
                else if (ALL_FUNCTIONS.Contains(token.Text))
                {        
                    var args = new List<decimal>();         
                    for (int j = 0; j < token.Arity; j++)
                    {
                        if (stack.Count == 0)
                            throw new InvalidOperationException($"Недостаточно аргументов для функции {token.Text}");
                        decimal arg = stack.Pop();
                        args.Add(arg);
                    }
                    if (!(args.Count > 1))
                        throw new InvalidOperationException($"Недостаточно аргументов для функции {token.Text}");
                    decimal result = token.Text switch
                    {
                        // Максимум: выбираем большее из всех чисел
                        "max" => args.Max(),
                        // Минимум: выбираем меньшее из всех чисел
                        "min" => args.Min(),
                        // Среднее арифметическое: сумма всех чисел, деленная на их количество
                        "arith" => args.Sum() / args.Count,
                        // Среднее геометрическое: корень n-ой степени из произведения всех чисел
                        "geom" => Mean.Geom(args),
                        // Среднее гармоническое: количество чисел, деленное на сумму их обратных величин
                        "harm" => Mean.Harm(args),
                        // Среднеквадратичное отклонение: корень из среднего квадрата отклонений от квадрата среднего
                        "sigma" => Mean.D(args),
                        _ => throw new InvalidOperationException($"Неизвестная функция: {token}")
                    };
                    stack.Push(result);
                }
                // Если токен - бинарный оператор, берём два операнда и применяем операцию
                else if (OPERATORS.Contains(token.Text))
                {
                    decimal b = stack.Pop(); // Второй операнд
                    decimal a = stack.Pop(); // Первый операнд
                    decimal result = token.Text switch
                    {
                        "+" => a + b,           // Сложение
                        "-" => a - b,           // Вычитание
                        "*" => a * b,           // Умножение
                        "/" => b == 0 ? throw new DivideByZeroException("Деление на ноль") : a / b,  // Деление с проверкой на ноль
                        "^" => (decimal)Math.Pow((double)a, (double)b),  // Возведение в степень
                        _ => throw new InvalidOperationException($"Неизвестный оператор: {token}")
                    };
                    stack.Push(result);
                }
            }
            // Возвращаем последний элемент стека - это результат вычисления
            return stack.Pop();
        }

        private static decimal Factorial(int n)
        {
            // Факториал не определён для отрицательных чисел
            if (n < 0)
                throw new InvalidOperationException("Факториал не определен для отрицательных чисел");
            
            // Базовый случай: 0! = 1 и 1! = 1
            if (n == 0 || n == 1)
                return 1;
            
            // Максимальное значение для факториала decimal
            // 20! = 2432902008176640000, 21! уже слишком большой
            if (n > 20)
                throw new InvalidOperationException($"Факториал {n} слишком большой для типа Decimal");
            
            // Вычисляем факториал итеративно: n! = n × (n-1) × (n-2) × ... × 2 × 1
            decimal result = 1;
            for (int i = 2; i <= n; i++)
            {
                result *= i;
            }
            return result;
        }
    }
}

