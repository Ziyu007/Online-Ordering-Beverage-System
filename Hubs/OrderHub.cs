using Microsoft.AspNetCore.SignalR;
using System.Threading.Tasks;

namespace Mini_Project.Hubs
{
    public class OrderHub : Hub
    {
        // Join a specific order group (for targeted updates)
        public async Task JoinOrderGroup(string orderId)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, $"Order_{orderId}");
            System.Console.WriteLine($"✅ Client {Context.ConnectionId} joined group Order_{orderId}");
        }

        // Leave a specific order group
        public async Task LeaveOrderGroup(string orderId)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"Order_{orderId}");
            System.Console.WriteLine($"🚪 Client {Context.ConnectionId} left group Order_{orderId}");
        }

        // Send order update to ALL clients (broadcast)
        public async Task SendOrderUpdate(string orderId, int status, string statusName, string pickUpTime)
        {
            System.Console.WriteLine($"📤 Broadcasting order update: {orderId} -> {statusName}");

            await Clients.All.SendAsync("ReceiveOrderUpdate", orderId, status, statusName, pickUpTime);
        }

        // Send order update to SPECIFIC ORDER GROUP (targeted)
        public async Task SendOrderUpdateToGroup(string orderId, int status, string statusName, string pickUpTime)
        {
            System.Console.WriteLine($"📤 Sending to group Order_{orderId}: {statusName}");

            await Clients.Group($"Order_{orderId}").SendAsync("ReceiveOrderUpdate", orderId, status, statusName, pickUpTime);
        }

        // Override connection events for debugging
        public override async Task OnConnectedAsync()
        {
            System.Console.WriteLine($"🔌 Client connected: {Context.ConnectionId}");
            await base.OnConnectedAsync();
        }

        public override async Task OnDisconnectedAsync(Exception exception)
        {
            System.Console.WriteLine($"🔌 Client disconnected: {Context.ConnectionId}");
            await base.OnDisconnectedAsync(exception);
        }
    }
}