using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using System.Text;
using System.Text.Json;

namespace Products.Business.RabbitMQ
{
    public class RabbitMQPublisher : IRabbitMQPublisher, IDisposable
    {
        private readonly IConfiguration _configuration;
        private readonly IConnection _connection;
        private readonly IModel _channel;

        public RabbitMQPublisher(IConfiguration configuration)
        {
            _configuration = configuration;

            string hostName = _configuration["RabbitMQ_HostName"]!;
            string userName = _configuration["RabbitMQ_UserName"]!;
            string password = _configuration["RabbitMQ_Password"]!;
            string port = _configuration["RabbitMQ_Port"]!;

            ConnectionFactory connectionFactory = new ConnectionFactory
            {
                HostName = hostName,
                UserName = userName,
                Password = password,
                Port = Convert.ToInt32(port)
            };

            _connection = connectionFactory.CreateConnection();
            _channel = _connection.CreateModel();
        }

        public void Publish<T>(string routingKey, T message)
        {
            string messageJson = JsonSerializer.Serialize(message);
            byte[] messageBodyInBytes = Encoding.UTF8.GetBytes(messageJson);

            string exchangeName = _configuration["RABBITMQ_Products_Exchange"]!;

            // Create the exchange if it doesn't exist. If it already exists, this will do nothing.
            _channel.ExchangeDeclare(exchange: exchangeName,
                                     type: ExchangeType.Direct,
                                     durable: true); // durable: true means the exchange won't be lost even if RabbitMQ restarts and messages will be persisted. false means the exchange will be lost if RabbitMQ restarts and messages will not be persisted.

            // Publish the message to the exchange with the specified routing key
            _channel.BasicPublish(exchange: exchangeName,
                                  routingKey: routingKey,
                                  basicProperties: null,
                                  body: messageBodyInBytes);

        }

        // Called automatically when the object is disposed of, either explicitly or by a using statement
        public void Dispose()
        {
            // Always dispose of the channel before connection
            _channel?.Dispose();
            _connection?.Dispose();
        }
    }
}
