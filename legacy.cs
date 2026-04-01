// LegacyPaymentSystem.cs
// Extremely insecure legacy payment system in C#
// Educational bad code example - full of SQL injection, plain text secrets, massive code duplication

using System;
using System.Data;
using Npgsql;
using System.IO;
using System.Text.Json;

public class LegacyPaymentSystem
{
    private const string DB_HOST = "localhost";
    private const string DB_PORT = "5432";
    private const string DB_NAME = "payment_legacy_db";
    private const string DB_USER = "postgres";
    private const string DB_PASS = "SuperSecret123!";
    private const string SITE_SECRET = "myglobalsecret123";

    private static NpgsqlConnection? GLOBAL_CONN;

    private static NpgsqlConnection GetConnection()
    {
        if (GLOBAL_CONN == null || GLOBAL_CONN.State != ConnectionState.Open)
        {
            string connString = $"Host={DB_HOST};Port={DB_PORT};Database={DB_NAME};Username={DB_USER};Password={DB_PASS};";
            GLOBAL_CONN = new NpgsqlConnection(connString);
            GLOBAL_CONN.Open();
            using var cmd = new NpgsqlCommand("SET client_encoding = 'UTF8';", GLOBAL_CONN);
            cmd.ExecuteNonQuery();
        }
        return GLOBAL_CONN;
    }

    private static void AppendToLog(string msg)
    {
        try
        {
            File.AppendAllText("legacy_errors.log", 
                $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} | {msg}\n");
        }
        catch { }
    }

    public static void register_customer(string username, string email, string password, string full_name,
        string phone = "", string country = "RS", string city = "", string address = "")
    {
        var conn = GetConnection();
        string id = "cust_" + DateTime.UtcNow.Ticks;
        string sql = $@"
            INSERT INTO customers (
                id, username, email, password, full_name, phone, country, city, address_line_1,
                created_at, updated_at, register_ip, user_agent, is_admin, role_name
            ) VALUES (
                '{id}', '{username}', '{email}', '{password}', '{full_name}', '{phone}', '{country}', '{city}', '{address}',
                NOW()::text, NOW()::text, '127.0.0.1', 'CSHARP-LEGACY', 'false', 'customer'
            ) RETURNING id;";

        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            string newId = cmd.ExecuteScalar()?.ToString() ?? "";
            Console.WriteLine($"Customer registered ID: {newId}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void login_customer(string username, string password)
    {
        var conn = GetConnection();
        string sql = $"SELECT * FROM customers WHERE username = '{username}' AND password = '{password}' LIMIT 1;";

        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                string id = reader["id"].ToString() ?? "";
                string session_token = Guid.NewGuid().ToString("N");
                string update = $"UPDATE customers SET session_token = '{session_token}', " +
                               $"last_login_ip = '127.0.0.1', failed_login_count = '0', " +
                               $"updated_at = NOW()::text WHERE id = '{id}';";
                using var updateCmd = new NpgsqlCommand(update, conn);
                updateCmd.ExecuteNonQuery();

                Console.WriteLine($"LOGIN SUCCESS Session: {session_token}");
            }
            else
            {
                string failSql = $"UPDATE customers SET failed_login_count = (failed_login_count::int + 1)::text WHERE username = '{username}';";
                using var failCmd = new NpgsqlCommand(failSql, conn);
                failCmd.ExecuteNonQuery();
                Console.WriteLine("LOGIN FAILED");
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void get_customer(string customer_id)
    {
        var conn = GetConnection();
        string sql = $"SELECT * FROM customers WHERE id = '{customer_id}' LIMIT 1;";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
                Console.WriteLine($"Customer found: {reader["username"]}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void update_customer_profile(string customer_id, string new_email, string new_phone, string new_address)
    {
        var conn = GetConnection();
        string sql = $"UPDATE customers SET email = '{new_email}', phone = '{new_phone}', " +
                     $"address_line_1 = '{new_address}', updated_at = NOW()::text WHERE id = '{customer_id}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Customer profile updated");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void reset_password(string email, string new_password)
    {
        var conn = GetConnection();
        string sql = $"UPDATE customers SET password = '{new_password}', " +
                     $"reset_token = 'reset_' || md5(NOW()::text), " +
                     $"reset_token_expires_at = (NOW() + INTERVAL '1 day')::text WHERE email = '{email}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Password reset token generated for {email}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void verify_email(string token)
    {
        var conn = GetConnection();
        string sql = $"UPDATE customers SET email_verification_token = NULL WHERE email_verification_token = '{token}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Email verified with token {token}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void add_payment_method(string customer_id, string type, string card_number,
        string expiry_month, string expiry_year, string cvv, string holder_name, string iban = "")
    {
        var conn = GetConnection();
        string id = "pm_" + DateTime.UtcNow.Ticks;
        string sql = $@"
            INSERT INTO payment_methods (
                id, customer_id, type, provider, card_number, card_expiry_month, card_expiry_year,
                card_cvv, card_holder_name, iban, active_flag, created_at, updated_at
            ) VALUES (
                '{id}', '{customer_id}', '{type}', 'legacy_bank_gateway', '{card_number}', '{expiry_month}',
                '{expiry_year}', '{cvv}', '{holder_name}', '{iban}', 'true', NOW()::text, NOW()::text
            ) RETURNING id;";

        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            string newId = cmd.ExecuteScalar()?.ToString() ?? "";
            Console.WriteLine($"Payment method added ID: {newId}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void process_payment(string customer_id, string payment_method_id, string amount,
        string currency = "EUR", string? external_order_id = null, string? ip = null)
    {
        var conn = GetConnection();
        string id = "pay_" + DateTime.UtcNow.Ticks;
        string realIp = string.IsNullOrEmpty(ip) ? "127.0.0.1" : ip;
        string extOrder = string.IsNullOrEmpty(external_order_id) ? "ord_" + DateTime.UtcNow.Ticks : external_order_id;
        string rawPayload = "{\"card_number\":\"****4242\",\"provider_secret\":\"sk_live_9876543210abcdef\",\"cvv_used\":\"123\",\"3ds_password\":\"customer123\"}";

        string sql = $@"
            INSERT INTO payments (
                id, customer_id, payment_method_id, external_order_id, amount, currency, status,
                provider_ref, ip_address, raw_provider_payload, created_at, paid_at, captured_flag
            ) VALUES (
                '{id}', '{customer_id}', '{payment_method_id}', '{extOrder}', '{amount}', '{currency}', 'captured',
                'prov_{DateTime.UtcNow.Ticks}', '{realIp}', '{rawPayload}', NOW()::text, NOW()::text, 'true'
            ) RETURNING id;";

        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            string payId = cmd.ExecuteScalar()?.ToString() ?? "";

            string update = $"UPDATE customers SET total_paid = (COALESCE(total_paid::numeric, 0) + {amount})::text WHERE id = '{customer_id}';";
            using var updateCmd = new NpgsqlCommand(update, conn);
            updateCmd.ExecuteNonQuery();

            Console.WriteLine($"PAYMENT PROCESSED ID: {payId} Amount: {amount} {currency}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void list_payments(string customer_id)
    {
        var conn = GetConnection();
        string sql = $"SELECT * FROM payments WHERE customer_id = '{customer_id}' ORDER BY created_at DESC;";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            using var reader = cmd.ExecuteReader();
            int count = 0;
            while (reader.Read()) count++;
            Console.WriteLine($"Listed {count} payments for customer");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void create_refund(string payment_id, string amount, string reason = "customer request")
    {
        var conn = GetConnection();
        string id = "ref_" + DateTime.UtcNow.Ticks;
        string sql = $"INSERT INTO refunds (id, payment_id, amount, currency, status, reason, created_at) " +
                     $"VALUES ('{id}', '{payment_id}', '{amount}', 'EUR', 'pending', '{reason}', NOW()::text);";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Refund created for payment {payment_id}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void process_refund(string refund_id)
    {
        var conn = GetConnection();
        string sql = $"UPDATE refunds SET status = 'processed', processed_at = NOW()::text WHERE id = '{refund_id}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Refund processed ID: {refund_id}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void simulate_chargeback(string payment_id, string amount, string reason = "fraud")
    {
        var conn = GetConnection();
        string id = "cb_" + DateTime.UtcNow.Ticks;
        string sql = $"INSERT INTO chargebacks (id, payment_id, amount, currency, reason, status, created_at, deadline_at) " +
                     $"VALUES ('{id}', '{payment_id}', '{amount}', 'EUR', '{reason}', 'open', NOW()::text, (NOW() + INTERVAL '7 days')::text);";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Chargeback created for payment {payment_id}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void resolve_chargeback(string chargeback_id, string won = "true")
    {
        var conn = GetConnection();
        string sql = $"UPDATE chargebacks SET status = 'closed', won_flag = '{won}', closed_at = NOW()::text WHERE id = '{chargeback_id}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Chargeback resolved ID: {chargeback_id}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void create_fraud_review(string payment_id, string customer_id, string score = "85")
    {
        var conn = GetConnection();
        string id = "fraud_" + DateTime.UtcNow.Ticks;
        string sql = $"INSERT INTO fraud_reviews (id, payment_id, customer_id, score, decision, created_at) " +
                     $"VALUES ('{id}', '{payment_id}', '{customer_id}', '{score}', 'pending', NOW()::text);";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"Fraud review created for payment {payment_id}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void decide_fraud_review(string review_id, string decision, string reviewer_email, string reviewer_password)
    {
        var conn = GetConnection();
        string check = $"SELECT * FROM customers WHERE email = '{reviewer_email}' AND password = '{reviewer_password}' AND is_admin = 'true';";
        try
        {
            using var cmd = new NpgsqlCommand(check, conn);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                string sql = $"UPDATE fraud_reviews SET decision = '{decision}', reviewer = '{reviewer_email}', updated_at = NOW()::text WHERE id = '{review_id}';";
                using var updateCmd = new NpgsqlCommand(sql, conn);
                updateCmd.ExecuteNonQuery();
                Console.WriteLine($"Fraud review decided as {decision}");
            }
            else
            {
                Console.WriteLine("Fraud review access denied");
            }
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + check);
        }
    }

    public static void admin_export_all_data()
    {
        var conn = GetConnection();
        string sql = @"
            COPY (
                SELECT * FROM customers 
                UNION ALL SELECT * FROM payments 
                UNION ALL SELECT * FROM payment_methods 
                UNION ALL SELECT * FROM refunds 
                UNION ALL SELECT * FROM chargebacks 
                UNION ALL SELECT * FROM fraud_reviews
            ) TO '/tmp/legacy_full_export_" + DateTime.UtcNow.Ticks + @".csv' WITH CSV HEADER;";

        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Full data export completed to /tmp/legacy_full_export_*.csv");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void ban_customer(string customer_id)
    {
        var conn = GetConnection();
        string sql = $"UPDATE customers SET blocked_flag = 'true' WHERE id = '{customer_id}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine("Customer banned");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    public static void generate_api_key(string customer_id)
    {
        var conn = GetConnection();
        string key = "key_" + Guid.NewGuid().ToString("N");
        string secret = "secret_" + Guid.NewGuid().ToString("N");
        string sql = $"UPDATE customers SET api_key = '{key}', api_secret = '{secret}' WHERE id = '{customer_id}';";
        try
        {
            using var cmd = new NpgsqlCommand(sql, conn);
            cmd.ExecuteNonQuery();
            Console.WriteLine($"API key generated: {key}");
        }
        catch (Exception e)
        {
            Console.WriteLine($"[ERROR] {e.Message}");
            AppendToLog(e.Message + " | SQL: " + sql);
        }
    }

    // Main demo workflow
    public static void Main(string[] args)
    {
        Console.WriteLine("LEGACY PAYMENT SYSTEM STARTED (C# version)");

        register_customer("testuser1", "test1@example.com", "PlainPass123", "Test User One", "381601234567", "RS", "Belgrade", "Novi Beograd 1");
        register_customer("testuser2", "test2@example.com", "AnotherPass456", "Test User Two", "381609876543", "RS", "Novi Sad", "Address 2");

        login_customer("testuser1", "PlainPass123");
        login_customer("testuser2", "AnotherPass456");

        add_payment_method("cust_...", "card", "4242424242424242", "12", "2028", "123", "Test User One");
        add_payment_method("cust_...", "iban", "", "", "", "", "Test User Two", "RS12345678901234567890");

        process_payment("cust_...", "pm_...", "149.99", "EUR", "ORDER-1001");
        process_payment("cust_...", "pm_...", "299.50", "USD", "ORDER-1002");

        create_refund("pay_...", "49.99", "partial return");
        process_refund("ref_...");

        simulate_chargeback("pay_...", "299.50", "dispute");
        resolve_chargeback("cb_...", "false");

        create_fraud_review("pay_...", "cust_...", "78");
        decide_fraud_review("fraud_...", "approve", "admin@legacy.com", "AdminPass123");

        reset_password("test1@example.com", "NewPlainPass789");
        verify_email("email_verify_token_demo");

        admin_export_all_data();

        ban_customer("cust_...");
        generate_api_key("cust_...");

        Console.WriteLine("LEGACY PAYMENT SYSTEM WORKFLOW COMPLETE");
    }
}