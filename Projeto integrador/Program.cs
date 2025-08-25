using System;
using System.Data.SqlClient;
using static System.Runtime.InteropServices.JavaScript.JSType;

class Program
{
    static readonly string connStr =
     @"Data Source=(LocalDB)\MSSQLLocalDB;
      AttachDbFilename=C:Users\Andreia\Documents\Visual Studio 2022\BandoDeDados\BancoIntegrador.mdf
      Integrated Security=True;
      Connect Timeout=30;";

    static void Main()
    {
        string opcao = "";

        do
        {
            Console.WriteLine("\n=== SISTEMA DE IMPRESSÕES SENAC ===\n" +
                              "1. Cadastrar novo aluno\n" +
                              "2. Comprar impressões (25 ou 50)\n" +
                              "3. Realizar impressão\n" +
                              "4. Consultar saldo de todos os alunos\n" +
                              "5. Consultar histórico\n" +
                              "6. Sair\n" +
                              "Escolha uma opção:");
            opcao = Console.ReadLine();

            switch (opcao)
            {
                case "1": CadastrarAluno(); break;
                case "2": ComprarImpressoes(); break;
                case "3": RealizarImpressao(); break;
                case "4": ListarAlunos(); break;
                case "5": ListarHistorico(); break;
            }

        } while (opcao != "6");

        Console.WriteLine("Sistema encerrado. Até mais!");
    }

    static void CadastrarAluno()
    {
        Console.Write("Nome do aluno: ");
        string nome = Console.ReadLine();

        using var conn = new SqlConnection(connStr);
        conn.Open();

        var cmd = new SqlCommand(
            "INSERT INTO Alunos (nome, saldoDeImpressoes) VALUES (@nome, 0)", conn);
        cmd.Parameters.AddWithValue("@nome", nome);

        try
        {
            cmd.ExecuteNonQuery();
            Console.WriteLine("Aluno cadastrado com sucesso!");
        }
        catch (SqlException ex)
        {
            // Se colocou UNIQUE em nome, aqui pega duplicado
            Console.WriteLine("Não foi possível cadastrar. Já existe um aluno com esse nome? " + ex.Message);
        }
    }

    static void ComprarImpressoes()
    {
        Console.Write("Nome do aluno: ");
        string nome = Console.ReadLine();

        Console.Write("Quantas fichas (25 ou 50)? ");
        if (!int.TryParse(Console.ReadLine(), out int qtd) || (qtd != 25 && qtd != 50))
        {
            Console.WriteLine("Só é permitido 25 ou 50.");
            return;
        }

        using var conn = new SqlConnection(connStr);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            // 1) Buscar aluno e saldo (com lock de atualização para evitar corrida)
            var cmdSel = new SqlCommand(
                "SELECT codigo, saldoDeImpressoes FROM Alunos WITH (UPDLOCK, ROWLOCK) WHERE nome = @nome",
                conn, tx);
            cmdSel.Parameters.AddWithValue("@nome", nome);

            using var rd = cmdSel.ExecuteReader();
            if (!rd.Read())
            {
                Console.WriteLine("Aluno não encontrado.");
                return;
            }

            int codAluno = rd.GetInt32(0);
            int saldoAntes = rd.GetInt32(1);
            rd.Close();

            int saldoDepois = saldoAntes + qtd;

            // 2) Atualiza saldo
            var cmdUp = new SqlCommand(
                "UPDATE Alunos SET saldoDeImpressoes = @saldo WHERE codigo = @cod",
                conn, tx);
            cmdUp.Parameters.AddWithValue("@saldo", saldoDepois);
            cmdUp.Parameters.AddWithValue("@cod", codAluno);
            cmdUp.ExecuteNonQuery();

            // 3) Registra compra
            var cmdCompra = new SqlCommand(
                "INSERT INTO Compras (codigoAluno, dataDaCompra, quantidadeComprada) VALUES (@cod, CAST(GETDATE() AS DATE), @qtd)",
                conn, tx);
            cmdCompra.Parameters.AddWithValue("@cod", codAluno);
            cmdCompra.Parameters.AddWithValue("@qtd", qtd);
            cmdCompra.ExecuteNonQuery();

            // 4) Historico
            var cmdHist = new SqlCommand(
                @"INSERT INTO Historico (codigoAluno, dataHistorico, tipoDeMovimentacao, saldoAntesDaMovimentacao, saldoAposAMovimentacao)
                  VALUES (@cod, CAST(GETDATE() AS DATE), 0, @antes, @depois)",
                conn, tx);
            cmdHist.Parameters.AddWithValue("@cod", codAluno);
            cmdHist.Parameters.AddWithValue("@antes", saldoAntes);
            cmdHist.Parameters.AddWithValue("@depois", saldoDepois);
            cmdHist.ExecuteNonQuery();

            tx.Commit();
            Console.WriteLine("Compra realizada com sucesso!");
        }
        catch (Exception ex)
        {
            tx.Rollback();
            Console.WriteLine("Erro na compra: " + ex.Message);
        }
    }

    static void RealizarImpressao()
    {
        Console.Write("Nome do aluno: ");
        string nome = Console.ReadLine();

        Console.Write("Quantas impressões deseja? ");
        if (!int.TryParse(Console.ReadLine(), out int qtd) || qtd <= 0)
        {
            Console.WriteLine("Quantidade inválida.");
            return;
        }

        using var conn = new SqlConnection(connStr);
        conn.Open();
        using var tx = conn.BeginTransaction();

        try
        {
            // 1) Buscar aluno e saldo com lock
            var cmdSel = new SqlCommand(
                "SELECT codigo, saldoDeImpressoes FROM Alunos WITH (UPDLOCK, ROWLOCK) WHERE nome = @nome",
                conn, tx);
            cmdSel.Parameters.AddWithValue("@nome", nome);

            using var rd = cmdSel.ExecuteReader();
            if (!rd.Read())
            {
                Console.WriteLine("Aluno não encontrado.");
                return;
            }

            int codAluno = rd.GetInt32(0);
            int saldoAntes = rd.GetInt32(1);
            rd.Close();

            if (qtd > saldoAntes)
            {
                Console.WriteLine("Saldo insuficiente.");
                return;
            }

            int saldoDepois = saldoAntes - qtd;

            // 2) Atualiza saldo
            var cmdUp = new SqlCommand(
                "UPDATE Alunos SET saldoDeImpressoes = @saldo WHERE codigo = @cod",
                conn, tx);
            cmdUp.Parameters.AddWithValue("@saldo", saldoDepois);
            cmdUp.Parameters.AddWithValue("@cod", codAluno);
            cmdUp.ExecuteNonQuery();

            // 3) Registra impressão
            var cmdImp = new SqlCommand(
                "INSERT INTO Impressoes (codigoAluno, dataDaImpressao) VALUES (@cod, CAST(GETDATE() AS DATE))",
                conn, tx);
            cmdImp.Parameters.AddWithValue("@cod", codAluno);
            cmdImp.ExecuteNonQuery();

            // 4) Historico
            var cmdHist = new SqlCommand(
                @"INSERT INTO Historico (codigoAluno, dataHistorico, tipoDeMovimentacao, saldoAntesDaMovimentacao, saldoAposAMovimentacao)
                  VALUES (@cod, CAST(GETDATE() AS DATE), 1, @antes, @depois)",
                conn, tx);
            cmdHist.Parameters.AddWithValue("@cod", codAluno);
            cmdHist.Parameters.AddWithValue("@antes", saldoAntes);
            cmdHist.Parameters.AddWithValue("@depois", saldoDepois);
            cmdHist.ExecuteNonQuery();

            tx.Commit();
            Console.WriteLine("Impressão realizada com sucesso!");
        }
        catch (Exception ex)
        {
            tx.Rollback();
            Console.WriteLine("Erro na impressão: " + ex.Message);
        }
    }

    static void ListarAlunos()
    {
        using var conn = new SqlConnection(connStr);
        conn.Open();

        var cmd = new SqlCommand("SELECT nome, saldoDeImpressoes FROM Alunos ORDER BY nome", conn);
        using var rd = cmd.ExecuteReader();

        Console.WriteLine("\n=== SALDOS ===");
        while (rd.Read())
        {
            Console.WriteLine($"{rd["nome"]}: {rd["saldoDeImpressoes"]} impressões");
        }
    }

    static void ListarHistorico()
    {
        using var conn = new SqlConnection(connStr);
        conn.Open();

        var cmd = new SqlCommand(@"
            SELECT h.dataHistorico, a.nome,
                   CASE WHEN h.tipoDeMovimentacao = 0 THEN 'COMPRA' ELSE 'IMPRESSÃO' END AS Tipo,
                   h.saldoAntesDaMovimentacao, h.saldoAposAMovimentacao
            FROM Historico h
            JOIN Alunos a ON a.codigo = h.codigoAluno
            ORDER BY h.dataHistorico DESC, a.nome", conn);

        using var rd = cmd.ExecuteReader();

        Console.WriteLine("\n=== HISTÓRICO ===");
        while (rd.Read())
        {
            Console.WriteLine($"{Convert.ToDateTime(rd["dataHistorico"]):yyyy-MM-dd} - {rd["nome"]} - {rd["Tipo"]} | Antes: {rd["saldoAntesDaMovimentacao"]}, Depois: {rd["saldoAposAMovimentacao"]}");
        }
    }
}