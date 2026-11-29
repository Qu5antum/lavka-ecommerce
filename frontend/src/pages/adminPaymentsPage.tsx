import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { paymentApi } from '../api/payment'
import { userApi } from '../api/user'
import type { PaymentResponseDto, PaymentStatisticsDto, PaymentStatus } from '../types/payment'
import { PaymentStatus as PStatus } from '../types/payment'
import type { FilterRequest } from '../types/filterRequest'
import type { UserResponseDto } from '../types/user'
import { UserRole } from '../types/user'
import Brand from '../components/Brand'
import '../style/adminPaymentsPage.css'

const PAGE_SIZE = 50

export default function AdminPaymentsPage() {
  const navigate = useNavigate()
  const [currentUser, setCurrentUser] = useState<UserResponseDto | null>(null)
  const [payments, setPayments] = useState<PaymentResponseDto[]>([])
  const [statistics, setStatistics] = useState<PaymentStatisticsDto | null>(null)
  const [loading, setLoading] = useState(true)
  const [paymentsLoading, setPaymentsLoading] = useState(false)
  const [error, setError] = useState('')

  const [selectedStatus, setSelectedStatus] = useState<string>('all')
  const [fromDateInput, setFromDateInput] = useState<string>('')
  const [toDateInput, setToDateInput] = useState<string>('')

  const [filters, setFilters] = useState<FilterRequest>({
    limit: PAGE_SIZE,
    offset: 0,
  })

  const fetchPaymentsData = useCallback(
    async (statusVal: string, activeFilters: FilterRequest) => {
      try {
        setPaymentsLoading(true)
        setError('')

        const statusNum = statusVal === 'all' ? undefined : (Number(statusVal) as PaymentStatus)

        const [paymentsData, statsData] = await Promise.all([
          paymentApi.getPaymentsAdmin(statusNum, activeFilters),
          paymentApi.getPaymentsStatistics().catch(() => null),
        ])

        setPayments(paymentsData)
        if (statsData) {
          setStatistics(statsData)
        }
      } catch (err: any) {
        setError(err.response?.data?.message || err.message || 'Failed to load payments data')
      } finally {
        setPaymentsLoading(false)
      }
    },
    []
  )

  useEffect(() => {
    async function initAdminPayments() {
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
        setError(err.response?.data?.message || err.message || 'Failed to initialize payments page')
      } finally {
        setLoading(false)
      }
    }

    initAdminPayments()
  }, [])

  useEffect(() => {
    if (!currentUser) return
    const allowedRoles = UserRole.Admin | UserRole.Manager | UserRole.Moderator
    if ((currentUser.roles & allowedRoles) === 0) return

    fetchPaymentsData(selectedStatus, filters)
  }, [currentUser, selectedStatus, filters, fetchPaymentsData])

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

  function getStatusLabel(status: PaymentStatus): { label: string; className: string } {
    switch (status) {
      case PStatus.Pending:
        return { label: 'Pending', className: 'status-pending' }
      case PStatus.Succeeded:
        return { label: 'Succeeded', className: 'status-approved' }
      case PStatus.Failed:
        return { label: 'Failed', className: 'status-suspended' }
      case PStatus.Refunded:
        return { label: 'Refunded', className: 'status-processing' }
      default:
        return { label: 'Unknown', className: '' }
    }
  }

  if (loading && !currentUser) return <div className="loading">Loading payments dashboard...</div>

  if (error && error.includes('Access Denied')) {
    return (
      <main className="admin-payments-page">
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
  const hasNextPage = payments.length === PAGE_SIZE
  const isFilterActive = selectedStatus !== 'all' || !!fromDateInput || !!toDateInput

  return (
    <main className="admin-payments-page">
      <header className="site-header">
        <div className="site-header__inner">
          <Brand />
          <Link to="/user/profile" className="button button--quiet">← Back to Admin Panel</Link>
        </div>
      </header>

      <div className="admin-container">
        <div className="admin-header-row">
          <h1>Payments Management</h1>
          <span className="admin-role-indicator">
            Logged in as: <strong>{currentUser?.userName}</strong>
          </span>
        </div>

        {error && <p className="form-message form-message--error">{error}</p>}

        {statistics && (
          <div className="stats-grid">
            <div className="stat-card stat-card-revenue">
              <span className="stat-label">Total Revenue</span>
              <span className="stat-value">${statistics.revenue.toFixed(2)}</span>
            </div>
            <div className="stat-card">
              <span className="stat-label">Total Transactions</span>
              <span className="stat-value">{statistics.total}</span>
            </div>
            <div className="stat-card">
              <span className="stat-label">Succeeded</span>
              <span className="stat-value text-success">{statistics.successfull}</span>
            </div>
            <div className="stat-card">
              <span className="stat-label">Pending</span>
              <span className="stat-value text-warning">{statistics.pending}</span>
            </div>
            <div className="stat-card">
              <span className="stat-label">Failed</span>
              <span className="stat-value text-danger">{statistics.failed}</span>
            </div>
            <div className="stat-card">
              <span className="stat-label">Refunded</span>
              <span className="stat-value text-info">{statistics.refunded}</span>
            </div>
          </div>
        )}

        <div className="filters-card">
          <form onSubmit={handleApplyFilters} className="filters-grid">
            <div className="filter-field">
              <label>Filter by Status</label>
              <select value={selectedStatus} onChange={handleStatusChange}>
                <option value="all">All Statuses</option>
                <option value={PStatus.Pending}>Pending</option>
                <option value={PStatus.Succeeded}>Succeeded</option>
                <option value={PStatus.Failed}>Failed</option>
                <option value={PStatus.Refunded}>Refunded</option>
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
                Apply Filters
              </button>
              {isFilterActive && (
                <button type="button" className="button button--quiet" onClick={handleResetFilters}>
                  Reset
                </button>
              )}
            </div>
          </form>
        </div>

        <div className="payments-table-card">
          <h2>Payments History ({payments.length})</h2>

          {paymentsLoading ? (
            <p className="loading">Loading payments...</p>
          ) : payments.length === 0 ? (
            <p className="no-payments">No payments found.</p>
          ) : (
            <>
              <div className="table-responsive">
                <table className="admin-payments-table">
                  <thead>
                    <tr>
                      <th>Payment ID</th>
                      <th>Order ID</th>
                      <th>User ID</th>
                      <th>Amount</th>
                      <th>Status</th>
                      <th>Provider ID</th>
                      <th>Created At</th>
                      <th>Actions</th>
                    </tr>
                  </thead>
                  <tbody>
                    {payments.map((payment) => {
                      const statusInfo = getStatusLabel(payment.status)
                      return (
                        <tr 
                          key={payment.id} 
                          className="payment-row-clickable"
                          onClick={() => navigate(`/admin/payments/${payment.id}`)}
                        >
                          <td className="payment-id-cell">{payment.id}</td>
                          <td className="payment-order-cell">{payment.orderId}</td>
                          <td className="payment-user-cell">{payment.userId}</td>
                          <td className="payment-amount-cell">${payment.amount.toFixed(2)}</td>
                          <td>
                            <span className={`status-badge ${statusInfo.className}`}>
                              {statusInfo.label}
                            </span>
                          </td>
                          <td className="provider-id-cell">
                            {payment.providerPaymentId ? payment.providerPaymentId : '—'}
                          </td>
                          <td className="payment-date-cell">
                            {new Date(payment.createdAt).toLocaleString()}
                          </td>
                          <td>
                            <Link 
                              to={`/admin/payments/${payment.id}`} 
                              className="button button--quiet"
                              onClick={(e) => e.stopPropagation()}
                            >
                              Details →
                            </Link>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <div className="payments-pagination">
                <button
                  type="button"
                  className="button button--quiet button--small"
                  disabled={currentOffset === 0 || paymentsLoading}
                  onClick={handlePrevPage}
                >
                  ← Previous
                </button>
                <span>Page {currentPage}</span>
                <button
                  type="button"
                  className="button button--quiet button--small"
                  disabled={!hasNextPage || paymentsLoading}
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