import api from './client'
import type { 
  OrderResponseDto, 
  UpdateOrderStatusDto, 
  OrderStatus,
  OrderResponseWithOutItemsDto,
  OrderResponseWithItemsAndUser,
} from '../types/order'
import type { FilterRequest } from '../types/filterRequest'


export const orderApi = {
  async createOrder(): Promise<OrderResponseDto> {
    const response = await api.post<OrderResponseDto>('/Order')
    return response.data
  },

  async getOrdersOfUser(filters?: FilterRequest): Promise<OrderResponseDto[]> {
    const params = Object.fromEntries(
      Object.entries(filters ?? {}).filter(([, value]) => value !== undefined && value !== null && value !== '')
    );

    const response = await api.get<OrderResponseDto[]>('/Order/Orders', { params });
    return response.data;
  },

  async getOrderOfUser(orderId: string): Promise<OrderResponseDto> {
    const response = await api.get<OrderResponseDto>(`/Order/${orderId}`)
    return response.data
  },

  async cancelOrder(orderId: string): Promise<string> {
    const response = await api.delete<string>(`/Order/${orderId}/Cancel`)
    return response.data
  },

  async getOrdersOfSeller(filters?: FilterRequest): Promise<OrderResponseWithOutItemsDto[]> {
    const params = Object.fromEntries(
      Object.entries(filters ?? {}).filter(([, value]) => value !== undefined && value !== null && value !== '')
    );

    const response = await api.get<OrderResponseWithOutItemsDto[]>('/Order/Orders/Seller', { params })
    return response.data
  },

  async getOrderWithItemsAndUser(orderId: string): Promise<OrderResponseWithItemsAndUser> {
    const response = await api.get<OrderResponseWithItemsAndUser>(
      `/Order/${orderId}/Seller/Detail`
    )
    return response.data
  },

  async updateStatusOfOrder(orderId: string, dto: UpdateOrderStatusDto): Promise<string> {
    const response = await api.put<string>(`/Order/${orderId}/Status`, dto)
    return response.data
  },

  async getOrdersAdmin(status?: OrderStatus, filters?: FilterRequest): Promise<OrderResponseDto[]> {
    const rawParams: Record<string, unknown> = {
      ...(filters ?? {}),
      status,
    };

    const params = Object.fromEntries(
      Object.entries(rawParams).filter(([, value]) => value !== undefined && value !== null && value !== '')
    );

    const response = await api.get<OrderResponseDto[]>('/Order/Orders/Admin', { params });
    return response.data;
  },

  async getOrderAdmin(orderId: string): Promise<OrderResponseDto> {
    const response = await api.get<OrderResponseDto>(`/Order/${orderId}/Admin`)
    return response.data
  },

  async getOrdersByUserIdAdmin(userId: string): Promise<OrderResponseDto[]> {
    const response = await api.get<OrderResponseDto[]>(`/Order/User/${userId}/Admin`)
    return response.data
  }
}