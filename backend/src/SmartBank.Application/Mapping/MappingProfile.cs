using AutoMapper;
using SmartBank.Application.DTOs;
using SmartBank.Domain.Constants;
using SmartBank.Domain.Entities;

namespace SmartBank.Application.Mapping;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        CreateMap<Customer, CustomerDto>()
            .ForMember(d => d.Username, o => o.MapFrom(s => s.User != null ? s.User.Username : null));

        CreateMap<Branch, BranchDto>();

        CreateMap<Account, AccountDto>()
            .ForMember(d => d.CustomerName, o => o.MapFrom(s => s.Customer.FullName))
            .ForMember(d => d.BranchCode, o => o.MapFrom(s => s.Branch.BranchCode))
            .ForMember(d => d.BranchName, o => o.MapFrom(s => s.Branch.Name));

        CreateMap<Transaction, TransactionDto>()
            .ForMember(d => d.AccountNo, o => o.MapFrom(s => s.Account.AccountNo))
            .ForMember(d => d.IsCredit, o => o.MapFrom(s =>
                s.TxnType == TxnTypes.Deposit || s.TxnType == TxnTypes.TransferIn || s.TxnType == TxnTypes.LoanDisburse));

        CreateMap<Transfer, TransferResultDto>()
            .ForMember(d => d.TransferId, o => o.MapFrom(s => s.Id))
            .ForMember(d => d.FromAccountNo, o => o.MapFrom(s => s.FromAccount.AccountNo))
            .ForMember(d => d.ToAccountNo, o => o.MapFrom(s => s.ToAccount.AccountNo))
            .ForMember(d => d.ToAccountName, o => o.MapFrom(s => s.ToAccount.Customer.FullName));

        CreateMap<Loan, LoanDto>()
            .ForMember(d => d.CustomerName, o => o.MapFrom(s => s.Customer.FullName))
            .ForMember(d => d.AccountNo, o => o.MapFrom(s => s.Account.AccountNo))
            .ForMember(d => d.Currency, o => o.MapFrom(s => s.Account.Currency));

        CreateMap<LoanRepayment, RepaymentDto>();
    }
}
