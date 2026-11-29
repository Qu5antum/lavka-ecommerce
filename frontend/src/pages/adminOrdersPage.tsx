import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { orderApi } from '../api/order'
import type { FilterRequest } from '../types/filterRequest'
import { userApi } from '../api/user'
import type { OrderResponseDto } from '../types/order'
import { OrderStatus } from '../types/order'
import type { UserResponseDto } from '../types/user'
import { UserRole } from '../types/user'
import Brand from '../components/Brand'
import '../style/adminOrdersPage.css'

const PAGE_SIZE = 50

export default function AdminOrdersPage() {
  const navigate = useNavigate()
  const [currentUser, setCurrentUser] = useState<UserResponseDto | null>(null)
  const [orders, setOrders] = useState<OrderResponseDto[]>([])
  const [loading, setLoading] = useState(true)
  const [ordersLoading, setOrdersLoading] = useState(false)
  const [error, setError] = useState('')

  const [selectedStatus, setSelectedStatus] = useState<string>('all')
  const [fromDateInput, setFromDateInput] = useState('')
  const [toDateInput, setToDateInput] = useState('')

  const [filters, setFilters] = useState<FilterRequest>({
    limit: PAGE_SIZE,
    offset: 0,
  })

  const fetchOrders = useCallback(
    async (statusVal: string, activeFilters: FilterRequest) => {
      try {
        setOrdersLoading(true)
        setError('')

        const statusNum = statusVal === 'all' ? undefined : (Number(statusVal) as OrderStatus)
        const data = await orderApi.getOrdersAdmin(statusNum, activeFilters)
        setOrders(data)
      } catch (err: any) {
        setError(err.response?.data?.message || err.message || 'Failed to load orders')
      } finally {
        setOrdersLoading(false)
      }
    },
    []
  )

  useEffect(() => {
    async function initAdminOrders() {
      try {
        setLoading(true)
        setError('')

        const profile = await userApi.getCurrentUserProfile()
        setCurrentUser(profile)

        const allowedRoles = UserRole.Admin | UserRole.Manager | UserRole.Moderator
        if (!profile || (profile.roles & allowedRoles) === 0) {
          setError('Access Denied: You do not have permission to view this page.')
          setLoading(false)
          return
        }
      } catch (err: any) {
        setError(err.response?.data?.message || err.message || 'Failed to initialize orders page')
      } finally {
        setLoading(false)
      }
    }

    initAdminOrders()
  }, [])

  useEffect(() => {
    if (!currentUser) return
    const allowedRoles = UserRole.Admin | UserRole.Manager | UserRole.Moderator
    if ((currentUser.roles & allowedRoles) === 0) return

    fetchOrders(selectedStatus, filters)
  }, [currentUser, selectedStatus, filters, fetchOrders])

  function handleStatusChange(e: React.ChangeEvent<HTMLSelectElement>) {
    const val = e.target.value
    setSelectedStatus(val)
    setFilters((prev) => ({
      ...prev,
      offset: 0,
    }))
  }

  function handleApplyFilters(e: FormEvent) {
    e.preventDefault()

    setFilters({
      fromDate: fromDateInput ? new Date(`${fromDateInput}T00:00:00`).toISOString() : undefined,
      toDate: toDateInput ? new Date(`${toDateInput}T23:59:59.999`).toISOString() : undefined,
      limit: PAGE_SIZE,
      offset: 0,
    })
  }

  function handleResetFilters() {
    setSelectedStatus('all')
    setFromDateInput('')
    setToDateInput('')
    setFilters({
      limit: PAGE_SIZE,
      offset: 0,
    })
  }

  function handlePrevPage() {
    const currentOffset = filters.offset ?? 0
    setFilters((prev) => ({
      ...prev,
      offset: Math.max(0, currentOffset - PAGE_SIZE),
    }))
  }

  function handleNextPage() {
    const currentOffset = filters.offset ?? 0
    setFilters((prev) => ({
      ...prev,
      offset: currentOffset + PAGE_SIZE,
    }))
  }

  function getStatusLabel(status: OrderStatus): { label: string; className: string } {
    switch (status) {
      case OrderStatus.Pending:
        return { label: 'Pending', className: 'status-pending' }
      case OrderStatus.PaymentPending:
        return { label: 'Payment Pending', className: 'status-pending' }
      case OrderStatus.Paid:
        return { label: 'Paid', className: 'status-approved' }
      case OrderStatus.Processing:
        return { label: 'Processing', className: 'status-processing' }
      case OrderStatus.Shipped:
        return { label: 'Shipped', className: 'status-shipped' }
      case OrderStatus.Delivered:
        return { label: 'Delivered', className: 'status-approved' }
      case OrderStatus.Cancelled:
        return { label: 'Cancelled', className: 'status-suspended' }
      default:
        return { label: 'Unknown', className: '' }
    }
  }

  if (loading && !currentUser) return <div className="loading">Loading page...</div>

  if (error && error.includes('Access Denied')) {
    return (
      <main className="admin-orders-page">
        <header className="site-header">
          <div className="site-header__inner">
            <Brand />
            <Link to="/main" className="button button--quiet">← Back to Catalog</Link>
          </div>
        </header>
        <div className="admin-container">
          <div className="access-denied-card">
            <h2>Access Denied</h2>
            <p>{error}</p>
            <Link to="/main" className="button button--dark admin-return-btn">
              Return to Catalog
            </Link>
          </div>
        </div>
      </main>
    )
  }

  const currentOffset = filters.offset ?? 0
  const currentPage = Math.floor(currentOffset / PAGE_SIZE) + 1
  const hasNextPage = orders.length === PAGE_SIZE
  const isFilterActive = selectedStatus !== 'all' || !!fromDateInput || !!toDateInput

  return (
    <main className="admin-orders-page">
      <header className="site-header">
        <div className="site-header__inner">
          <Brand />
          <Link to="/user/profile" className="button button--quiet">← Back to Admin Panel</Link>
        </div>
      </header>

      <div className="admin-container">
        <div className="admin-header-row">
          <h1>Orders Management</h1>
          <span className="admin-role-indicator">
            Logged in as: <strong>{currentUser?.userName}</strong>
          </span>
        </div>

        <div className="filters-card">
          <form onSubmit={handleApplyFilters} className="filters-grid">
            <div className="filter-field">
              <label>Filter by Status</label>
              <select value={selectedStatus} onChange={handleStatusChange}>
                <option value="all">All Statuses</option>
                <option value={OrderStatus.Pending}>Pending</option>
                <option value={OrderStatus.PaymentPending}>Payment Pending</option>
                <option value={OrderStatus.Paid}>Paid</option>
                <option value={OrderStatus.Processing}>Processing</option>
                <option value={OrderStatus.Shipped}>Shipped</option>
                <option value={OrderStatus.Delivered}>Delivered</option>
                <option value={OrderStatus.Cancelled}>Cancelled</option>
              </select>
            </div>

            <div className="filter-field">
              <label>From Date</label>
              <input
                type="date"
                value={fromDateInput}
                onChange={(e) => setFromDateInput(e.target.value)}
              />
            </div>

            <div className="filter-field">
              <label>To Date</label>
              <input
                type="date"
                value={toDateInput}
                onChange={(e) => setToDateInput(e.target.value)}
              />
            </div>

            <div className="filter-actions">
              <button type="submit" className="button button--dark">
                Apply
              </button>
              {isFilterActive && (
                <button type="button" className="button button--quiet" onClick={handleResetFilters}>
                  Reset Filters
                </button>
              )}
            </div>
          </form>
        </div>

        {error && <p className="form-message form-message--error">{error}</p>}

        <div className="orders-table-card">
          <h2>All Orders ({orders.length})</h2>

          {ordersLoading ? (
            <p className="loading">Loading orders...</p>
          ) : orders.length === 0 ? (
            <p className="no-orders">No orders found.</p>
          ) : (
            <>
              <div className="table-responsive">
                <table className="admin-orders-table">
                  <thead>
                    <tr>
                      <th>Order ID</th>
                      <th>User ID</th>
                      <th>Total Amount</th>
                      <th>Status</th>
                      <th>Created At</th>
                      <th>Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {orders.map((order) => {
                      const statusInfo = getStatusLabel(order.status)
                      return (
                        <tr
                          key={order.id}
                          className="order-row-clickable"
                          onClick={() => navigate(`/admin/orders/${order.id}`)}
                        >
                          <td className="order-id-cell">{order.id}</td>
                          <td className="order-user-id-cell">{order.userId}</td>
                          <td className="order-amount-cell">${order.totalAmount.toFixed(2)}</td>
                          <td>
                            <span className={`status-badge ${statusInfo.className}`}>
                              {statusInfo.label}
                            </span>
                          </td>
                          <td className="order-date-cell">
                            {new Date(order.createdAt).toLocaleString()}
                          </td>
                          <td>
                            <Link
                              to={`/admin/orders/${order.id}`}
                              className="button button--quiet"
                              onClick={(e) => e.stopPropagation()}
                            >
                              Details →
                            </Link>
                          </td>
                        </tr>
                      )
                    })}
                  </tbody>
                </table>
              </div>

              <div className="orders-pagination">
                <button
                  type="button"
                  className="button button--quiet button--small"
                  disabled={currentOffset === 0 || ordersLoading}
                  onClick={handlePrevPage}
                >
                  ← Previous
                </button>
                <span>Page {currentPage}</span>
                <button
                  type="button"
                  className="button button--quiet button--small"
                  disabled={!hasNextPage || ordersLoading}
                  onClick={handleNextPage}
                >
                  Next →
                </button>
              </div>
            </>
          )}
        </div>
      </div>
    </main>
  )
}